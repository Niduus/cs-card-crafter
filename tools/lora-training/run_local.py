# Copyright (c) 2026 Niduus. All rights reserved.
"""Trains one character LoRA on this PC (CPU), for CS Art Maker. Nothing is uploaded anywhere.

python run_local.py --set <training set folder> --base <DreamShaper .safetensors> --out <lora .safetensors>
Prints "step i/n ..." lines that the app reads for its progress bar.
"""
import argparse
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import torch  # noqa: E402
import train_lora as T  # noqa: E402


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--set", required=True)
    parser.add_argument("--base", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--threads", type=int, default=max(1, (os.cpu_count() or 4) - 2))
    parser.add_argument("--steps", type=int, default=0)
    parser.add_argument("--checkpoints", type=int, default=4)
    parser.add_argument("--resume", default="")
    args = parser.parse_args()

    torch.set_num_threads(args.threads)
    sets = T.find_sets(args.set)
    config, images = sets[0]
    items = T.load_items(images)
    print(f"Training {config.get('Character')} ({config.get('Trigger')}) on {len(items)} pictures, {args.threads} CPU threads", flush=True)

    from diffusers import StableDiffusionPipeline
    print("Loading the base model...", flush=True)
    pipe = StableDiffusionPipeline.from_single_file(args.base, torch_dtype=torch.float32, safety_checker=None)
    tmp = args.out + ".partial"
    T.train(pipe, items, config, tmp, "cpu", steps=args.steps or None, log_every=10,
            checkpoints=args.checkpoints, resume_path=args.resume or None)
    os.replace(tmp, args.out)
    for leftover in (tmp + ".checkpoint.safetensors", args.resume):
        if leftover and os.path.exists(leftover):
            os.remove(leftover)
    print(f"DONE {args.out}", flush=True)


if __name__ == "__main__":
    main()
