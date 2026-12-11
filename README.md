# CS Card Crafter

Created by [Niduus](https://github.com/Niduus). A card maker for **Chaos Spells**, the way
[YGO Card Crafter](https://github.com/Niduus/ygo-card-crafter) is one for YGO Omega: fill in the card, build its
effects from blocks on an event sheet, and watch the card face and its text update as you go. It saves real
`.cscard` files and installs them straight into the game.

![The effects sheet](docs/screenshots/window-effects.png)

![Game cards drawn by the crafter](docs/screenshots/faces.png)

## Download

Get `CSCardCrafter.exe` from the [Releases](../../releases) page. It is one file and needs nothing installed.
It finds the game by itself: first from the s&box editor's own project list (`steamapps/common/sbox/config/addons.json`,
in any Steam library, found through Steam's own install path), then next to the crafter, then by looking through Documents, Desktop, Downloads,
`source/repos`, GitHub, OneDrive and the top of each drive for `chaos_spells.sbproj`. Only if none of that finds it
does a **Choose the game folder…** button appear, and what was checked is written to
`%APPDATA%\CSCardCrafter\find-game.txt`. **Game folder…** (bottom right) always lets you pick another copy. Cards added
to or removed from the game folder while the crafter is open show up straight away.

If cards, images or search ever look wrong, the crafter's log `%APPDATA%\CSCardCrafter\crafter-log.txt` lists the
game folder it used, how many cards it read, and every card file or image it couldn't read, with the reason.

## Building from source

1. Clone with the game inside it: `git clone --recursive https://github.com/Niduus/cs-card-crafter`
   (or `git submodule update --init` in an existing clone).
2. Run it: `dotnet run --project src/CsCardCrafter.App` (needs the .NET 8 SDK).
3. It finds the game in `external/chaos_spells_sbox`. Use **Game folder…** to point it at your own
   `chaos_spells_sbox` checkout instead, so **Add to game** writes into the project you open in s&box.

## Adding cards to the game

**Add to game** makes the card an official game card, with nothing to move by hand:

- the card file goes in its collection folder beside the game's own cards, `Assets/cards/<collection>/<name>.cscard`
  (by Mastery, or `spirit`, `quickcast`, `fusion`, `series`);
- a new card gets the next free card ID (regular cards count up from the highest; Spirit and Fusion cards use 10000+);
- its artwork is copied into `Assets/cards/art`;
- the project's export list is checked for `cards/*` (and put back if the editor lost it);
- with **Commit to git** ticked, the card and its art are committed in the game folder, ready to push.

A card opened from the game (the search bar, or Browse, **Open to edit**) is written back where it is, keeping its ID.

## Editing the game's cards

Two ways to find a card, side by side at the top left: a dropdown of every card in the game's order, and a search
bar. The search bar searches every card file in the game's `Assets/cards` folder, every collection. Type
part of a name ("snare") or the game's own search words (`cost:2 fire`, `mastery:ice`, `text:stun`, `keyword:sturdy`;
hover the bar for the full list); names that start with what you typed come first. Click a card, or arrow to it and
press Enter (Enter alone opens the best match), and it opens for editing; **Save** writes it back to its own file. If
the card you're leaving has unsaved changes, the crafter asks first. The Browse tab lists the same cards with their
faces. Opening a card never changes it: only your edits do. Game cards keep their hand-written text, so when you change a value such as Combat, the old number in the text is changed with it where it's unmistakable ("Combat: 600", or a number that appears once); otherwise a note under the face says to change the text on the Text tab.

## Tower versions

Every card has a Tower version for the game's Tower mode (game v0.8.173): the same card with what the Tower changes.
The **Tower** tab shows what it changes and lets you edit it: banned in the Tower, copy limit, Combat, a designer's
note and the Tower card text. **Forge from the PvP card** writes it again with the Tower scale (damage x1.5/100, HP
/100, Blades, Mantles, Shields and Traps as %, HP costs scaled), keeping the card's own words with the new numbers.
Tick **Edit the Tower version's effects** to edit its blocks on the Effects tab (the face shows the Tower version), and
**Write the Tower text from the Tower effects** to have its text written as you go. Anything you change makes the side
hand-made, so the game's forge leaves it as it is. **Same as PvP** drops the Tower side.

## How it works

| Tab | What it does |
| --- | --- |
| **Card** | Name, Mastery (and Duo Masteries), card type, deck, copy limit, up to 3 costs, Combat value and target, Blade / Mantle / Shield / Trap values, Lifesteal, Spirit points and uses, Anchored, keywords (picked from a dropdown of the game's keywords, each shown as a chip with × to remove it; every keyword is also written into the card text's keyword line, hand-written text included), series, face marks (only one, no reshuffle, fusion), artwork and credits. Picking a Mastery or type sets the background, crest and icons the game uses for it. |
| **Effects** | One row per effect: where it works (Hand, Field, Combat, Abyss, Void...), how often (once per turn, round or Conflict), and five columns, **WHEN**, **IF**, **COST**, **THEN**, **ALWAYS**. **+ Add** lists the game's own blocks for that column; fill in their blanks in place. |
| **Text** | The printed text, one `{BEG}…{END}` paragraph per effect. With auto text on, it is written from the blocks in Chaos Spells wording (oracle.md): "Combat: 650 Storm damage to target enemy, Then you gain 2 250 damage Blades." Text you type yourself always wins. The keyword panel explains every keyword on the card. |
| **Data** | The `.cscard` file exactly as it will be saved. |
| **Browse** | Every card in the game, sorted by Mastery, Mana Count, then A to Z, with one search bar. **Open to edit** edits a game card in place; **New card from this one** starts from a copy. The Blocks column shows how many of a card's effects already run on blocks in the game. |

**Innate conditions.** "Activate only if this card has 1 or more Spirit activations": add an **Innate condition**
on the Effects tab and put IF blocks in it. When they don't hold, the card can't be activated. It prints first on
the card.

The card face on the right is drawn with the game's own layout, fonts and art. The **Checks** list under it warns
about anything that would keep the card out of play (no ID, dev card, Spirit points, unknown blocks...).

## One source of truth

The crafter doesn't keep its own copy of the rules. `external/chaos_spells_sbox` is the game repo (a git
submodule on its `dev` branch), and `CsCardCrafter.Core` compiles the game's `Code/Cards`, `Code/Rules`,
`Code/Board` and `Code/Decks/DeckList.cs` straight from it, as the game's own `tools/CoreChecks` does. So the
blocks, their names and sentences, the card text colours, keywords and sort order are always the game's. When the
game gets a new block, update the submodule and it shows up in the **+ Add** menus.

## CS Art Maker

A separate app in this repo: a free, local art generator for Chaos Spells card art (stable-diffusion.cpp on Vulkan,
DreamShaper 8), with character sheets, area fixes, card-frame cropping and a Claude helper. Released as
`art-v<version>`. See [docs/art-maker.md](docs/art-maker.md).

## Projects

| Path | What it is |
| --- | --- |
| `src/CsCardCrafter.Core` | No UI: the game's code, card files (`CardFile`, `GameFolder`), text writing (`OracleText`, `EffectWriter`, `CardWriter`) and `CardChecks`. |
| `src/CsCardCrafter.App` | The Avalonia app. `CardFaceView` draws the card face. |
| `tests/CsCardCrafter.Tests` | `dotnet test`: every game card round-trips unchanged, oracle wording, install. |
| `.github/workflows/release.yml` | Bumping `<Version>` in `Directory.Build.props` on main (or pushing a `v*` tag) builds, tests and publishes a GitHub Release with the exe and zip. Needs a `GAME_REPO_TOKEN` secret that can read the game repo. |
| `tools/Screenshots` | Renders the app without a screen into PNGs (`docs/screenshots`). |
| `src/CsArtMaker.*`, `tests/CsArtMaker.Tests`, `tools/ArtScreenshots` | CS Art Maker (see `docs/art-maker.md`); its own version in `src/ArtMaker.props` and release workflow `art-release.yml`. |

The Thousand Eyed series (game v0.8.179) adds blocks for attaching cards from any field, detaching, rules on attached cards and Fusion Cast locks; the writer prints them as the cards do ("(Excluding this card)", "[qc], You can detach this card:", "While this card is your Aura, when ...").

## Copyright

Copyright (c) 2026 Niduus. All rights reserved. CS Card Crafter is made for Chaos Spells (created by Niduus and
Winterpaw22). The code is not licensed for copying, redistribution or reuse without written permission.
