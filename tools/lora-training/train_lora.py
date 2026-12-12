# Copyright (c) 2026 Niduus. All rights reserved.
"""Trains a character LoRA for CS Art Maker on this PC (run_local.py calls it; nothing is uploaded anywhere).

Input: a training set CS Art Maker writes to <home>/training/<character>:
images/NNN.png + NNN.txt captions and config.json (trigger word, class, steps).
Output: <character>.safetensors in kohya format (lora_unet_...), which stable-diffusion.cpp and
CS Art Maker load directly. Only the painting model (UNet) is trained, so it works with every prompt.
"""
import glob
import json
import math
import os
import random
import sys
import time

import torch
import torch.nn.functional as F
from PIL import Image


def find_sets(root):
    """Every training set under root: (config, images folder), one per character."""
    sets = []
    for path in sorted(glob.glob(os.path.join(root, "**", "config.json"), recursive=True)):
        images = os.path.join(os.path.dirname(path), "images")
        if os.path.isdir(images):
            with open(path) as f:
                sets.append((json.load(f), images))
    if not sets:
        sys.exit("No training sets found. Add the dataset with your CS Art Maker training zip (Add Input).")
    return sets


def load_items(folder):
    items = []
    for png in sorted(glob.glob(os.path.join(folder, "*.png"))):
        txt = os.path.splitext(png)[0] + ".txt"
        caption = open(txt).read().strip() if os.path.exists(txt) else ""
        items.append((png, caption))
    if not items:
        sys.exit("The training set has no pictures.")
    return items


def bucket_size(width, height, resolution):
    """Keeps the picture's shape: about resolution^2 pixels, sides a multiple of 64."""
    scale = math.sqrt(resolution * resolution / (width * height))
    w = max(256, int(round(width * scale / 64)) * 64)
    h = max(256, int(round(height * scale / 64)) * 64)
    return w, h


def load_picture(path, resolution, flip):
    image = Image.open(path).convert("RGB")
    w, h = bucket_size(image.width, image.height, resolution)
    image = image.resize((w, h), Image.LANCZOS)
    if flip:
        image = image.transpose(Image.FLIP_LEFT_RIGHT)
    tensor = torch.from_numpy(__import__("numpy").asarray(image).copy()).float() / 127.5 - 1.0
    return tensor.permute(2, 0, 1).unsqueeze(0)


def add_lora(unet, rank):
    from peft import LoraConfig
    config = LoraConfig(r=rank, lora_alpha=rank, init_lora_weights="gaussian",
                        target_modules=["to_k", "to_q", "to_v", "to_out.0", "proj_in", "proj_out", "ff.net.0.proj", "ff.net.2"])
    unet.add_adapter(config)
    return [p for p in unet.parameters() if p.requires_grad]


def save_kohya(unet, path):
    from peft.utils import get_peft_model_state_dict
    from diffusers.utils import convert_state_dict_to_kohya
    from safetensors.torch import save_file
    # PEFT names (lora_A/lora_B) with the unet. prefix -> kohya names (lora_unet_..., lora_down/lora_up, alpha).
    state = {"unet." + k: v for k, v in get_peft_model_state_dict(unet).items()}
    kohya = convert_state_dict_to_kohya(state)
    kohya = {k: v.detach().to(torch.float16).contiguous().cpu() for k, v in kohya.items()}
    save_file(kohya, path, metadata={"ss_network_module": "networks.lora", "made_by": "CS Art Maker notebook"})
    return kohya


def train(pipe, items, config, out_path, device, steps=None, log_every=50, checkpoints=4, resume_path=None, save_every=25):
    """pipe: a StableDiffusionPipeline. Trains a LoRA on its UNet and saves it to out_path.

    checkpoints: how many times along the way (25%, 50%, 75% for 4) a usable LoRA is saved to
    <out_path>.checkpoint.safetensors and "CHECKPOINT <step> <path>" is printed, so the app can paint a test picture
    and the person can stop early. resume_path: where the training state is kept so a stopped run can continue.
    """
    from diffusers import DDPMScheduler
    steps = steps or int(config.get("Steps", 1500))
    resolution = int(config.get("Resolution", 512))
    rank = int(config.get("Rank", 16))
    lr = float(config.get("LearningRate", 1e-4))
    cuda = device.startswith("cuda")
    weight_dtype = torch.float16 if cuda else torch.float32

    noise_scheduler = DDPMScheduler.from_config(pipe.scheduler.config)
    unet, vae, text_encoder, tokenizer = pipe.unet, pipe.vae, pipe.text_encoder, pipe.tokenizer
    vae.requires_grad_(False)
    text_encoder.requires_grad_(False)
    unet.requires_grad_(False)
    vae.to(device, dtype=torch.float32)  # fp16 VAE encode can overflow to NaN
    text_encoder.to(device, dtype=weight_dtype)
    unet.to(device, dtype=weight_dtype)
    params = add_lora(unet, rank)
    for p in params:
        p.data = p.data.float()
    unet.enable_gradient_checkpointing()  # much less memory (about 5 GB on CPU at 512 px)
    optimizer = torch.optim.AdamW(params, lr=lr, weight_decay=1e-2)
    scheduler = torch.optim.lr_scheduler.LambdaLR(optimizer, lambda s: min(1.0, (s + 1) / 100) * 0.5 * (1 + math.cos(math.pi * s / steps)))
    scaler = torch.amp.GradScaler("cuda", enabled=cuda)

    # Encode every picture once (and its mirror), and every caption once.
    latents_cache, text_cache = [], {}
    with torch.no_grad():
        for path, caption in items:
            for flip in (False, True):
                pixels = load_picture(path, resolution, flip).to(device, dtype=torch.float32)
                latents_cache.append((vae.encode(pixels).latent_dist, caption))
            if caption not in text_cache:
                ids = tokenizer(caption, padding="max_length", max_length=tokenizer.model_max_length, truncation=True, return_tensors="pt").input_ids
                text_cache[caption] = text_encoder(ids.to(device))[0]
        empty = tokenizer("", padding="max_length", max_length=tokenizer.model_max_length, return_tensors="pt").input_ids
        text_cache[""] = text_encoder(empty.to(device))[0]

    start = 0
    if resume_path and os.path.exists(resume_path):
        try:
            from peft.utils import set_peft_model_state_dict
            state = torch.load(resume_path, map_location=device, weights_only=False)
            if state.get("steps") == steps and state.get("rank") == rank and state.get("pictures") == len(items):
                set_peft_model_state_dict(unet, state["lora"])
                optimizer.load_state_dict(state["optimizer"])
                scheduler.load_state_dict(state["scheduler"])
                start = int(state["step"])
                random.setstate(state["random"])
                print(f"Resuming from step {start}/{steps}", flush=True)
            else:
                print("The saved progress is for different settings or pictures; starting over.", flush=True)
        except Exception as error:  # a damaged file must not stop training
            print(f"Could not resume ({error}); starting over.", flush=True)

    marks = sorted({steps * i // checkpoints for i in range(1, checkpoints)}) if checkpoints > 1 else []
    unet.train()
    started = time.time()
    losses = []
    for step in range(start, steps):
        dist, caption = random.choice(latents_cache)
        latents = (dist.sample() * vae.config.scaling_factor).to(weight_dtype)
        noise = torch.randn_like(latents)
        timesteps = torch.randint(0, noise_scheduler.config.num_train_timesteps, (1,), device=device).long()
        noisy = noise_scheduler.add_noise(latents, noise, timesteps)
        # Now and then train without the caption, so the trigger word carries the look rather than the full sentence.
        hidden = text_cache["" if random.random() < 0.05 else caption]
        with torch.autocast("cuda", dtype=torch.float16, enabled=cuda):
            pred = unet(noisy, timesteps, hidden).sample
        loss = F.mse_loss(pred.float(), noise.float())
        optimizer.zero_grad(set_to_none=True)
        scaler.scale(loss).backward()
        scaler.unscale_(optimizer)
        torch.nn.utils.clip_grad_norm_(params, 1.0)
        scaler.step(optimizer)
        scaler.update()
        scheduler.step()
        losses.append(loss.item())
        if (step + 1) % log_every == 0 or step == steps - 1:
            per = (time.time() - started) / (step + 1 - start)
            print(f"step {step + 1}/{steps}  loss {sum(losses[-log_every:]) / len(losses[-log_every:]):.4f}  "
                  f"{per:.2f} s/step  about {per * (steps - step - 1) / 60:.1f} min left", flush=True)
        if resume_path and ((step + 1) % save_every == 0 or step + 1 in marks) and step + 1 < steps:
            # Progress is saved every few minutes, so a stop, a crash or the PC turning off loses at most that much.
            from peft.utils import get_peft_model_state_dict
            tmp = resume_path + ".tmp"
            torch.save({"step": step + 1, "steps": steps, "rank": rank, "pictures": len(items),
                        "lora": get_peft_model_state_dict(unet), "optimizer": optimizer.state_dict(),
                        "scheduler": scheduler.state_dict(), "random": random.getstate()}, tmp)
            os.replace(tmp, resume_path)
        if step + 1 in marks:
            check = out_path + ".checkpoint.safetensors"
            save_kohya(unet, check + ".tmp")
            os.replace(check + ".tmp", check)
            print(f"CHECKPOINT {step + 1} {check}", flush=True)
    unet.eval()
    return save_kohya(unet, out_path)
