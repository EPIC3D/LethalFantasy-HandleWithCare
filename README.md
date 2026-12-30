<p align="center">
  <img src="docs/assets/handle_with_care_banner.png" alt="LethalFantasy Handle With Care" width="600">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FEPIC3D%2FLethal-Fantasy-Projects%2Fmain%2Fdownloads.json&query=%24.repos.HandleWithCare.total&color=green&label=Total%20Downloads" alt="Total Downloads">
  <img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FEPIC3D%2FLethal-Fantasy-Projects%2Fmain%2Fdownloads.json&query=%24.repos.HandleWithCare.latest&color=blue&label=Latest%20Release" alt="Latest Release Downloads">
</p>

<br>

# LethalFantasy – Handle With Care

A small, silly BepInEx plugin for **LethalFantasy**. Poke, pat and tickle Akipo
and the Twins – while they hold you in the lobby, in Akipo's hug, lap and foot
massage poses, or when you walk up to them in the lobby – and they react. Keep
poking and they get more and more annoyed, a bit like clicking a unit too often
in an old RTS.

Push your luck too far and she will make you regret it. Handle with care.

| You do | She does |
| --- | --- |
| Poke her face | Giggles, gets flustered, then smug, frowns – and finally gets mad (darkened eyes) |
| Poke her eye | It hurts! A hurt face, and it annoys her much faster (glasses protect her eyes – Blue's, or Red's if you dress her in some) |
| Boop her lips | Akipo and Blue blush, Red flirts |
| Poke her chest (each side separately) | Blushes or teases, depending on who she is; only the poked side jiggles (the game's own breast physics, pushed from your direction) |
| Pinch a Twin's butt | Red flirts briefly, Blue hates it; the pinched side jiggles |
| Tickle her soles or tummy | Laughs (Blue doesn't think it's funny); shoes block it, socks don't |
| Poke her legs | Akipo answers with her shin/thigh lines |
| Pat the top of her head (hold the mouse and stroke left/right) | Gets happy, calms down and leans into your hand – stroke slowly… |
| Caress her face or soles the same way | Enjoys it – or gets flustered, depending on how you do it |
| Hold the mouse on her chest or butt, then let go | A stronger poke, the longer you wind up |
| Keep poking while she is mad | She has had enough. Find out. |
| Be patient, gentle and curious | There is a lot more. We won't tell you what. |

Stuck? There is a [spoiler cheat sheet](docs/SPOILERS.md) – but try to find things out yourself first.

- **Real hitboxes:** the click is tested against the character's own 3D model in
  her current pose, so it works in every camera view and pose.
- **Expressions** use the game's own dialogue-portrait faces, shown on the 3D model.
- **Lines** are existing game lines, picked per character and situation (around
  360). They appear in the normal dialogue box in your game language, and are
  voiced if [LethalFantasy-TTS](https://github.com/EPIC3D/LethalFantasy-TTS) is
  installed (0.5.2 or newer for the full experience). The same line never comes twice in a row.
- **Each character has her own personality:**

  | | Akipo – young, innocent, shy | Red – extroverted, vain, flirty | Blue – introverted |
  | --- | --- | --- | --- |
  | Tolerance | Neutral | Tolerant (+1) | Low (-1) – dislikes every touch except headpats |
  | Face | Giggles, then gets annoyed | Barely bothers her | Never giggles |
  | Chest | Very embarrassed | Teasing and smug for a long time; when she is fond of you, she enjoys it | Startled, then coldly annoyed |
  | Tickling | Laughs | Laughs for a long time | Not funny to her |
  | Headpats | Calm her | Calm her more (forgiving) | The only touch she likes |

- **Affection** – the game's own affection progress – makes everyone more
  patient: at full affection a poke annoys her half as much and she calms down
  twice as fast. Blue only softens at maximum affection.
- **Where:**
  - *Held in the lobby* (any level-select tab): face, eyes, mouth, headpat, chest,
    soles.
  - *Akipo's hug:* face, eyes, mouth, headpat, chest. *Lap:* chest and tummy.
    *Foot massage:* soles only.
  - *Free roam in the lobby:* anything within arm's reach (Akipo is tall – her
    legs and feet). With one of the game's perks you can also do extreme sports.
- **Sounds** come from the game itself: picking up food (face, legs), a gravel
  step (shoes), glass (her glasses), the cauldron "bloop" (chest, butt) and a
  grass rustle (headpat). The cauldron sound only loads after you have played a
  level once – the first time you return to the lobby, the mod records it
  silently on your own PC and uses it from then on.
- She calms down by herself if you leave her alone, a little. The rest is up to you.
- **Hints in the game:** in the lobby, look for the rose-coloured orb and the
  notice board. The orb gives you a hint for what you have not found yet, and
  explains what you have.

Supports **LethalFantasy beta 1.0.3** (Akipo, Red twin, Blue twin).

**LethalFantasy** is made by **LadyAlice** – support the original game on
[Patreon](https://www.patreon.com/cw/LadyAliceR18). This is an unofficial
fan-made mod and is not affiliated with or endorsed by the game's creator.

> **Disclaimer:** This software is provided "as is", without warranty of any
> kind. Use it at your own risk. The author accepts no responsibility for any
> damage, data loss or game issues resulting from its use. In `Classic` drop
> mode the mod **can close the game on purpose** – save your progress first.
> See [LICENSE](LICENSE) for details.

## Download

Get the ready-to-use package from the [Releases](../../releases) page. It
contains `BepInEx\plugins\HandleWithCare\HandleWithCare.dll`, the BepInEx plugin, and beside it
`game-versions.txt`, the list of game versions it was tested with.

## Installation

1. Install **[BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (x64, 5.4.x)** into the LethalFantasy folder and start the game once.
2. Unzip the package into the LethalFantasy folder (so the DLL ends up in
   `<LethalFantasy>\BepInEx\plugins\HandleWithCare\`).
3. Start the game, go to the lobby and let a character pick you up – or walk up
   to one.

Optional: play one level and return to the lobby once, so the cauldron
"bloop" gets recorded for chest pokes.

> **Updating from 0.10.0 or older?** The plugin has a new file and folder name.
> If you want to keep the `sounds` folder (your own sounds and the recorded
> ones), move it from `BepInEx\plugins\LFPoke\` to
> `BepInEx\plugins\HandleWithCare\`. Then delete the old `LFPoke` folder.
>
> **Updating from 0.11.0 or older?** Your settings are kept. The file has a new
> name, `HandleWithCare.cfg`; the mod renames the old `com.epicopy.lfpoke.cfg`
> by itself at the first start.

## Configuration

Everything can be tuned in `<LethalFantasy>\BepInEx\config\HandleWithCare.cfg`
(created on the first start) – reach, patience, talk frequency, sounds and more.
See **[docs/CONFIGURATION.md](docs/CONFIGURATION.md)** for every setting and for
adding your own sounds.

## Building from source

Requirements: .NET SDK (any version that can build `netstandard2.1`) and a local
LethalFantasy install **with BepInEx 5** – the build references the game's own
`Assembly-CSharp.dll`, Unity, MagicaCloth and BepInEx assemblies, which are not
part of this repository.

```powershell
# 1. Tell the build where your game is
Copy-Item GamePath.props.example GamePath.props
#    then edit GamePath.props -> <LethalFantasyDir>

# 2. Build
dotnet build src\LFPoke\LFPoke.csproj -c Release
```

You can also pass the path directly:
`dotnet build src\LFPoke\LFPoke.csproj -c Release -p:LethalFantasyDir="D:\Games\LethalFantasy"`

The animation bundles are not in this repository. Without them the mod builds,
but the scenes that need them stay off. The crawl clips can be made from the
`manabound.bundle` of a [Manabound](https://github.com/EPIC3D/LethalFantasy-Manabound)
release before building (needs Python with UnityPy):
`python -I assets\fours\make_bundle.py <manabound.bundle> assets\fours\hwc_fours.bundle`

### Repository layout

```
src/LFPoke/Plugin.cs        Plugin entry
src/LFPoke/PokeRunner.*.cs  Poses, moods, reactions, free roam, sounds – one file per feature
src/LFPoke/Patches.cs       Harmony patches
src/LFPoke/MeshPick.cs      3D model hitbox: which body part a click hit
src/LFPoke/Lines.cs         Dialogue line keys per character and situation
src/LFPoke/Personality.cs   Per-character tolerance and the game's affection
src/LFPoke/ClipRecorder.cs  Records the cauldron sound once to a local WAV file
src/LFPoke/Wav.cs           WAV writer
assets/fours/make_bundle.py Makes the bundle with the crawl clips
assets/fours/make_cradle.py Makes the bundle with the carrying pose
tools/pack.py               Builds the mod and makes the release zip
docs/CONFIGURATION.md       All settings and custom sounds
```

## Notes

- This is an unofficial fan mod and is not affiliated with the LethalFantasy developers.
- **Game content in the DLL:** the released `HandleWithCare.dll` contains three of Akipo's
  animation clips (*Crawl Start*, *Crawl Loop Fwd*, *Crawl Stop*), taken from the
  game's own alpha build. They are the intellectual property of the game's
  author, **LadyAlice**, and are **not** covered by this project's MIT license.
  They are not in this repository.
- **Mixamo:** 63 of the movements in the DLL (walking and turning, sitting, lying
  down and sleeping, looking around, waving and other gestures) are based on
  animations from [Mixamo](https://www.mixamo.com) by Adobe, converted to her skeleton. They are part of the mod only, are **not**
  covered by the MIT license, and are not in this repository.
- No other game content is included or redistributed: no game, Unity, BepInEx or
  Harmony binaries, no game audio and no dialogue text. The mod only refers to
  the game's own lines and sounds by their internal names; the game shows and
  plays them from your own installation.

## License

[MIT](LICENSE), except for the animation clips in the released DLL (see Notes).

## Support

If you enjoy the game, please support its author, LadyAlice, first:
<https://www.patreon.com/cw/LadyAliceR18>.

If you'd also like to support this mod:

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/E6Z42AUOBQ)
