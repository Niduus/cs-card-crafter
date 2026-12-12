# CS Art Maker

A free art generator that runs on your own PC and makes pictures in the Chaos Spells card style. It is its own app
(`CSArtMaker.exe`), released separately from CS Card Crafter as `art-v<version>`.

- **Engine:** [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp), Windows Vulkan build. Vulkan
  runs on AMD cards ROCm and DirectML leave out, like the RX 580 (8 GB). No Python.
- **Model:** DreamShaper 8 (SD 1.5), plus optional free add-ons: LCM (fast drafts), IP-Adapter Plus with CLIP Vision
  H (keeps a character looking like their card art), and ControlNet pose / scribble / canny guides.
- **Everything is local:** models, pictures, character sheets and notes live in the Art Maker folder
  (`%USERPROFILE%\CS Art Maker` by default).

## Setup (first run)

1. Extract both exes from the zip into one folder and run `CSArtMaker.exe`. It opens on **Setup**.
2. **Chaos Spells game:** it looks in `Documents\s&box projects\chaos_spells`; otherwise choose the folder.
3. **Download everything** (about 8 GB) or **Download what's needed** (DreamShaper 8 + engine, about 2.2 GB).
   Downloads resume if stopped.
4. **Make a test picture.** If it fails, try Graphics device `vulkan0`/`vulkan1` and press **Open log**.
5. **Connect to Claude** adds the helper to the Claude desktop app's config (`mcpServers.cs-art`; the old config is
   backed up). Restart the Claude desktop app.

![Setup](screenshots/art-setup.png)

## Create

Describe the picture, pick a Mastery look and press **Preview** (first pictures, about a minute each, no
finishing) or **Make final** (painted and finished at the **Final size**). Design first, bake last: preview until the
pose, armour and look are right, fix hands and faces, then press **Finish** on the one you like. Characters added with **Add a character** (any number), or else named in the description,
bring their character sheet: look, must-haves, corrections, and reference pictures.

- **Mark area to fix:** drag boxes over what is wrong (6 fingers, a wrong crossguard), say what it should show, and
  press **Fix marked area**. Only the boxes are repainted; the rest stays exactly as it was.
- **Vary** makes close variations. **Finish** enlarges it to the Final size and repaints it tile by tile for detail.
- **No background** paints on a plain backdrop and cuts the subject out (transparent PNG, ISNet background remover
  from Setup, a few seconds on the CPU). **Remove background** does the same for any picture.
- **Keep as reference** adds the picture to the character's reference pictures.
- The live tracker under the buttons shows the stage, step, seconds per step, % of the whole job, time so far and
  time left, and keeps ticking between engine reports.
- Finished pictures get their bottom corners repainted automatically (Settings > Clean corners), which removes the
  signatures and watermarks SD 1.5 sometimes invents; the negative prompt also weights them out.
- **Card frame** shows the card's art window (drag to move, scroll to zoom). **Use as card art** crops to it and
  sets it as the card's art in the game folder (old art and card file go to `backups`).

## Cut-ins (videos)

Master Duel-style "ace" cut-ins from a picture: press **Make cut-in video** on Create (or choose a picture on the
**Cut-ins** tab). The character is cut out (ISNet) and flies in over the blurred scenery they were painted in, with
Mastery-coloured speed lines, an impact flash and camera shake, a light sweep, Mastery particles (embers, snow,
sparks, smoke, leaves, runes...) and the name on a slanted band, then fades out. It is 2.5D (layers moved by a
camera), not AI video, so a 1080p clip renders on the CPU in well under a minute and the character stays exactly as
painted. Options: scenery (the original picture, Mastery colours only, or another picture), Mastery, name and a
line under it, side it flies in from, length (1.5-8 s), impact, 1080p or 720p, and **Transparent** (WebM with alpha,
to overlay in the game). Needs the **Video encoder** (FFmpeg from BtbN/FFmpeg-Builds on GitHub, Setup tab). Claude
can make them too (`make_cutin`). True AI video (AnimateDiff) would take 15-30 minutes per 2-second 512 px clip on an
RX 580 and wobble, so it is not used.

![Cut-ins](screenshots/art-cutins.png)

## Settings (quality)

Presets: **Fast** (no finishing), **Standard** (1024 px, one light detail pass), **High detail** (default: first
picture 768 px, Real-ESRGAN to 1536 px, one detail pass with the ControlNet Tile guide), **Maximum** (2048 px, two
passes). **Final size** picks the finished long side (1024-2304 px; the Create tab can override it per run). Every value is explained on the tab and saved as you change it; Claude uses the same settings (`quality`
tool). Finishing repaints the enlarged picture in overlapping tiles (640 px, 96 px overlap, blended with soft
seams), so any final size fits in 8 GB; a single 1536 px pass needs about 9 GB and fails on an RX 580, and 768 px
tiles spill out of its graphics memory (about 5x slower, with the PC stalling).

**This PC > Keep the PC responsive** (on by default) runs the engine at below-normal priority, leaves two CPU cores
free and keeps 1 GB of graphics memory for Windows (`--max-vram -1`).

![Settings](screenshots/art-settings.png)

## Characters

Each sheet holds a look, **Must always** rules (the swords of Nyxara, Yharim and their Inspired forms are spelled
out), **Never** rules, notes from corrections, and reference pictures. Card art crops are added automatically once
the game folder is known. Ticked pictures are shown to the model; close-ups (a sword) work best unticked unless the
scene is about them.

**Sheet pictures** paints quick plain-background views of the character (front, back, side, face close-up, weapon
close-up, outfit detail) without finishing, so a look or an armour change can be tried in a few minutes instead of a
full finished scene. **Change to try** adds words for this batch only (e.g. "spiked silver pauldrons"); **Rough
drafts** makes them in seconds with the LCM model. **Keep as reference** adds a good one to the reference pictures.
A new character gets front, back and face pictures as soon as it is first saved. **Start from their card art** (on by default) cuts the character out of their
first reference picture (the card art) and places them on the grey backdrop as the starting point, so the real
armour, colours and face carry over: front view (strength 0.42 plus the Canny outline guide), face close-up (the
head, found as the thickest column mass at the top, 0.45), outfit (0.45), weapon (0.62), side (0.74) and back (0.78).
Wide creatures such as dragons use the wide shape. Back and side views are still partly invented; a per-character
LoRA is what makes those exact. Sheet pictures use no Mastery mood (only the character's own colours), pull
harder on the reference pictures (at least 0.85) so they follow the card art.

**Signature clean-up** runs on every picture: rough previews and drafts, sheet pictures, Vary results and before
any Finish, not only finished pictures. Both bottom corners are repainted as plain continued background.

**Design sheet** puts every detail of a character in one house-format picture (the format of the old Nyxara5
sheet): title and status (Draft/Approved), front, 3/4, side and back views, portrait and eye detail, each armour,
body or pattern part with short notes, the weapon (full view plus close-ups) and the colour palette. Write parts as
`Name (group): note; note` (groups: armour, body, detail, weapon) and colours as `Name #RRGGBB`. Pictures come from
the reference pictures by what they show ("side view", "gauntlets up close"), so nothing is invented; an empty
slot names the picture still missing. **Make design sheet picture** saves it to the library (MCP:
`make_design_sheet`; `save_character` takes `parts`, `palette`, `status`).

**Combines** (fusion and Inspired forms) names the characters a form is made of, e.g. Yharim the Inspired Defender
combines Yharim and Yharon. A form without its own LoRA borrows its parts' LoRAs at half strength.

**Training (on this PC).** A LoRA teaches the model one character's exact look from their reference pictures.
Everything happens on your PC; nothing is uploaded. **Set up trainer** downloads the training software once (about
1.5 GB: uv, Python 3.12, PyTorch for the CPU, diffusers, peft). **Train this character** (one at a time) then builds a picture set from the ticked references (originals, mirrors, full-body/upper-body/face crops on
grey, with captions), trains on the CPU at below-normal priority and installs the result in the sheet (trigger word
`cs<name>`, weight 0.8, dragons 0.85). Expect roughly 2-4 hours per character on an 8-core desktop, so run it
overnight. At 25, 50, 75 and 100% it paints two test pictures (full figure and face, the same prompt and seed each
time, from the LoRA alone with no reference pictures) on the graphics card while the CPU keeps training; they appear
in the library as training tests, so you can judge them and press **Stop** early. A stopped run continues from its
last checkpoint next time. More good reference pictures (kept sheet pictures) give a better LoRA. The log is in
`training/<character>-training.log`.

![Characters](screenshots/art-characters.png)

## No text, ever (text finder)

Every new, fixed, reworked, finished and sheet picture is read by a text finder (PP-OCRv4 detector, 5 MB, downloaded
once from PyPI inside RapidOCR's package; runs on the CPU in 1-4 s). It reads big pictures in full-size pieces so small
signatures aren't missed, keeps only line-shaped boxes (writing, not armour detail), paints each patch out with the
surrounding scenery, and reads again (up to three rounds). The corner clean-up still runs too.

## Directions in "What to make"

Plain directions change a character for that picture only; everything they don't mention stays 1:1 with the sheet:
- **Outfit:** "remove Nyxara's armour" (plain fitted underclothes, never nude), "put her in a white dress". Armour words,
  armour must/never rules and full-body references are left out for that picture; face references stay; LoRA weight 0.6.
- **Hair:** "put her hair up" keeps the hair colour, drops the length/style words.
- **Weapon:** "without her sword" drops the weapon.
- **Cape:** "Yharim removing his cape..." lifts "never a cape" rules for the one whose cape it is.
- **She/her/he/his** refer to the last named character; possessives ("Nyxara's") decide whose thing changes.
- Characters doing something together (giving, holding, sleeping, fighting...) are painted action-first without
  look-alike pictures (they would fuse the characters); then fix each character's area with only that character.

## Group scene tab (characters one by one)

For art with several characters (unification art, up to 6), use the **Group scene** tab (or the helper's
`compose_scene`). Each character is painted ALONE with only their own sheet, references and LoRA, cut out, and placed
where you say (Far left .. Far right, Back/Middle/Front), with a soft contact shadow and an optional tint toward the
scene's light. Then only a thin band around each outline is repainted so they sit in the scene; the exact figure pixels
are put back on top, so faces, outfits and weapons are never repainted. Afterwards, stamp weapons and fix small things.

## Group scenes (two or more characters)

With 2-4 characters, one shared reference/LoRA pass melts them into a single hybrid. So the scene is painted first with
a place for each character (left, middle, right) and, when the pose guide is installed, a standing figure for each,
with no references; then each character's column is repainted with only their own sheet, references and LoRA.
For other layouts, use a pose or sketch guide and fix each character's area.

## Pop (Settings)

"Pop" (0 off .. 1 strong, default 0.5) adds rim light, glowing veins, texture, embers and particles to the prompt and
grades finished pictures with clarity, bloom and vibrance. Style only: it never changes a character's design.

## Weapons stay 1:1 (weapon stamp)

Every character's weapon must match its portrayal exactly, so the AI never draws it. The Claude helper's `stamp_weapon`
cuts the real weapon out of the character's weapon reference (their "sword up close, full blade" picture, or any `ref:N`),
turns and scales it so its hilt and tip land on two points in the picture, and draws it in pixel for pixel. Then only a
thin seam around it is repainted so it sits in the scene's light; the weapon's own pixels are put back on top afterwards.

- **Rotation:** any angle, from the hilt and tip points.
- **Seen at an angle:** `tip_scale` narrows (pointing away) or widens (toward the viewer) the tip end in perspective.
- **Mid-slash:** `swing` adds a fading trail of the same weapon turned back around the hilt, under the exact weapon.
- **Hands:** `keep` boxes (fingers wrapping the grip) stay on top of the weapon.
- **Light:** `colour_match` nudges its tint toward the scene (0 = exact reference colours, default 0.25).

Weapon close-up references are left out of LoRA training (set version 2): the LoRA learns the character, the stamp
supplies the weapon. Captions of armed characters say "holding a sword" so the weapon stays separate.

## Claude helper

`CSArtMakerMcp.exe` is an MCP server the Claude desktop app starts. It gives Claude the same tools as the app
(`create`, `fix`, `rework`, `view` with a grid for marking areas, `sketch_guide` for pose/scribble layouts,
`read_character`, `save_character`, `add_note`, `add_reference`, `make_sheet`, `train_characters`, `remove_background`, `make_cutin`, `quality`,
`use_as_card_art`, `history`, `mark`...). Claude
reads the sheets, writes the prompt, looks at the results and fixes them; your corrections are saved as notes so later
pictures keep them. Only one picture job runs on the graphics card at a time (`gpu.lock`), app or helper.

## Limits

- SD 1.5 at 512-768 px is less detailed than some of the existing card art; **Finish** helps. Exact faces need a
  per-character LoRA (Characters > Training, on the CPU overnight; the RX 580 can't train on its graphics card).
- Expect roughly a minute per picture on an RX 580, more with references and guides.

## For developers

- `src/CsArtMaker.Core`: setup/downloads, the engine runner, `DglWriter` (writes a DGL script per job), prompts,
  character sheets, the picture library, the game's cards, and the MCP tools.
- `src/CsArtMaker.App`: the window app (built in code, no XAML). `src/CsArtMaker.Mcp`: the helper exe.
- `tests/CsArtMaker.Tests`: `dotnet test`. Engine scripts can be checked with `sd-cli -M dgl --script x.dgl --check`.
- `tools/ArtScreenshots`: renders the app headless (`output home game` arguments).
- Version: `src/ArtMaker.props`. Errors are written to `crash.log` in the Art Maker folder and shown in a window. Bumping it on main publishes a release (`.github/workflows/art-release.yml`).

## App limits (always on)

Every restriction the app applies is listed in one place (`Prompting/Limits.cs`) and shown:

- **Create tab:** an "App limits" panel under What to make, plus an amber note while you type whenever the description runs into one (for example "naked" says they will wear plain clothes instead).
- **Group scene tab:** the same panel.
- **Settings:** the full list at the top.
- **Claude:** `art_status` lists them, and `create` replies say which ones a request hit.

Settings > App limits has a switch for each limit that can be turned off (No text, Characters 1:1, Weapons 1:1, Dragons look healthy), for example when the text finder flags something that isn't text. No nude or sexual pictures always stays on; Our characters only and Everything stays on this PC describe how the app is built and have nothing to switch.

The limits: no nude or sexual pictures (nudity words become plain fitted clothes and the engine always avoids nudity), no text, characters 1:1, weapons 1:1, our characters only, everything stays on this PC, dragons look healthy.

## Design locks (every character)

Each sheet has design locks (`Characters/DesignLocks.cs`): a part held exactly as designed, with the drifts it must never show.

- **Automatic:** every part whose look names a colour (eyes, hair, armour, scales, wings, horns, cape, skin) is locked to those colours, and every other colour for that part is kept out ("amber eyes", "purple armor"). This covers all sheets with no typing.
- **Typed:** Characters > Design locks, one per line `part = how it must look | drifts`. A typed lock replaces that part's automatic one; with no drifts typed, every other colour is kept out. MCP `save_character` takes `locks`; `read_character` lists the locks in force.
- **Weapon colours:** colours only the weapon has never bleed onto armour or trim. When the weapon is not in the picture ("without her sword", or a face close-up/portrait), its references, notes and locks are dropped and its colour, glow, lightning, runes and aura are kept out of the whole picture.
- **Group pictures:** a drift another character in the picture really has ("blue eyes" next to a blue-eyed character) is not kept out.

## Weapons only when asked, standing guides for turnarounds

- A character holds their weapon only when the description names one (sword, scythe, weapon...) or an action that needs one (fighting, slashing, duel, armed...). Otherwise their weapon, its references, notes, locks, colours and glow are left out of that picture.
- Sheet body views (front, back, side) get a standing stick-figure pose guide (two arms, two legs, whole body, facing the right way) instead of starting from the card art's action pose, plus missing-limb terms in the avoid list. Other pictures also avoid missing legs/arms.

## Training set v3 (identity captions)

Captions name only what changes between training pictures (framing, view, background, the weapon and its glow), never face, hair, eyes or armour. Whatever a caption leaves out is what the trigger word learns, so a character's whole design binds to their trigger. Weapon close-ups (any weapon word, scythes included) stay out of training. Training tests use the clean sheet style and the standing pose guide. Set version 3: older runs start over on the new set.

## Faces stay 1:1 (0.1.28-0.1.29)

- A fix whose description is about a face ("her face", "eyes", "expression") uses only the sheet's face, eye, skin and hair words, those locks, and the face/portrait references at 0.9 or more. Armour words never reach the skin.
- Every new picture of one character (create and finish, not drafts or group scenes) goes through the face finder (RetinaFace MobileNetV2 onnx, 12 MB, downloaded once from the uniface GitHub release). The largest face is repainted from the character's portrait at 0.5 strength. The picture from before the repaint is kept, and its id is shown in the notes.
- Turn it off under Settings > Repaint each character's face from their portrait.

## Face stamp (0.1.30)

- Painting can't reproduce an exact face, so a character's real face is put in from the card art instead, the same way the weapon stamp works.
- How: the face finder's five landmarks (eyes, nose, mouth corners) line up the canonical face with the new face (move, turn, scale). Colours are matched halfway to the new light, and the face is blended through a soft oval from brows to chin.
- Canonical face: a reference whose "shows" says "canonical face" or "face from card art" (add_reference with a box around the card-art face).
- Used only when the head looks the same way (difference in nose offset of 0.22 eye-widths or less). Turned heads fall back to the portrait repaint.
- 0.1.31: the stamped face is shaded by the scene (`FaceStamp.Relight`). Her features and colours stay, while the painted picture's broad light and shadow (blurred over 0.18 eye-widths) and some of its coloured light replace the card art's lighting.
- 0.1.32: after the stamp and relight, a 0.3-strength face-only painting pass over the head (canonical refs at 0.8) redraws the face in the picture's brushwork, so it doesn't look pasted on.

## SDXL art model (0.1.33)

- Settings > Art model: DreamShaper 8 (SD 1.5, the default) or DreamShaper XL Turbo (SDXL), which has to be downloaded on Setup (6.9 GB checkpoint plus the 335 MB fp16-fix SDXL VAE from Hugging Face).
- With XL (`Engine/XlModel`), every job gets family `sdxl`, the fp16-fix VAE, 8 steps (5 for drafts), CFG 2 and dpm++2m karras. New pictures and fixes are painted at about one megapixel. IP-Adapter references, ControlNet guides, the LCM draft LoRA and character LoRAs are SD 1.5 only, so they are left out, and the reply says so. The face stamp gives the face.
- XL scripts pass `sd-cli --check` on the pinned engine (plain, masked and tiles).

## Nano Banana Pro, online (0.1.35)

Settings > Art model > **Nano Banana Pro (Google, online)** paints through Google's Gemini image API with your own
API key (make one at aistudio.google.com on a project with billing; Google charges per picture). Paste it in
Settings > Google API key and press **Check key**, which lists the image models the key can use.

- Create sends the description, each character's sheet (look, design locks, Must/Never, notes, "no weapon" when
  none is asked for) as plain sentences, plus up to 14 of their reference pictures: card-art face first, then card
  art and design-sheet crops. Weapon close-ups stay home when no weapon is in the picture.
- Fix sends the whole picture with what the marked area should show; only the marked area of Google's answer is
  blended back, so the rest stays pixel for pixel.
- Pictures come back at 1K/2K/4K (Settings > Google picture size), so there is no finish pass and no face stamp.
  The text finder and background removal still run on this PC.
- The key is saved as google-key.dat in the Art Maker folder, encrypted to your Windows account (DPAPI). With the
  other art models nothing is sent anywhere.
- Model ids: gemini-3-pro-image (Nano Banana Pro), nano-banana-pro-preview (its preview name), gemini-3.1-flash-image (cheaper, less exact).

### Nano Banana 3 and layered group scenes (0.1.36)

- The online model defaults to **gemini-nano-banana-3** (Nano Banana 3). If Check key doesn't list it, pick one it does.
- "No background" asks Google for a real transparent PNG (imageConfig background TRANSPARENT). A model that can't
  is asked again for a plain backdrop, and the figure is cut out here with the Background remover.
- Two to four characters (Create or Group scene, online): the background is painted alone with no names in it,
  then each character alone on a transparent layer with only their own references, then they are placed side by
  side with contact shadows and the scene's light (LightMatch), and one online pass blends only the outlines.
  Every figure's own pixels are put back afterwards, so faces and armour are never repainted.
- The layers stay as separate files next to the picture: outputs/<day>/<id>-layers/00-background.png,
  01-<name>.png, ... (full-size, transparent, drawing order), for re-layering in any editor.
