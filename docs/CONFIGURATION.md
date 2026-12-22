# Configuration

Everything can be tuned in `<LethalFantasy>\BepInEx\config\com.epicopy.lfpoke.cfg`
(created on the first start). The game reads it at startup, so restart the game after a change.

## Settings

| Section | Setting | Default | What it does |
| --- | --- | --- | --- |
| General | `Enabled` | `true` | Turn the mod on/off |
| Mood | `LevelThresholds` | `0,3,6,10,15` | Annoyance where each of the 5 moods starts |
| Mood | `CalmDownDelay` / `CalmDownPerSecond` | `6` / `0.3` | How fast she forgives you (seconds of quiet before she calms down, annoyance forgiven per second) |
| Face | `EyeSize` / `MouthSize` | `0.3` / `0.45` | Eye and mouth zones, relative to the distance between her eyes |
| Chest | `BreastBoneShare` | `0.3` | How much the breast (and butt) physics bones must move a spot for it to count (higher = smaller area) |
| Chest | `AnnoyancePerPoke` | `2` | Chest poke strength; scales each character's own value (`2` = as designed) |
| Chest | `JiggleForce` | `120` | Physics push strength (game footsteps use 150-225), `0` = off |
| Headpat | `CalmPerPat` | `3` | How much a pat calms her; scales each character's own value (`3` = as designed) |
| Headpat | `Stroke` | `true` | Headpat (and face / sole caress) by holding the mouse and moving it left and right; `false` = one click is one pat |
| Headpat | `GentleStrokeSpeed` | `0.2` | Strokes slower than this (screen widths per second) count as gentle |
| Headpat | `Hearts` | `true` | Little hearts at your hand while she enjoys it |
| Face | `EyeFlinch` | `true` | An eye poke makes her jerk her head away |
| Chest | `PowerPoke` | `true` | Hold the mouse on her chest or butt and release: the longer, the stronger (up to 2x, more with the Brawny class) |
| Chest | `FondPokesInARow` / `FondForgetSeconds` | `3` / `12` | When she enjoys chest pokes: how many in a row before it gets too much, and the quiet seconds after which she has forgotten them |
| Hands | `Hands3D` | `true` | Free roam: your own 3D hands reach out and touch her (strokes, massage, fist pokes); `false` = only the classic 2D hand icon |
| Hands | `SkinDent` | `true` | Her soft skin gives way under your 3D hands; `false` = no dent |
| Hold | `IdleReactions` / `IdleSeconds` | `true` / `30` | Lie still in her hand for a while… she notices |
| Hold | `FingerCage` | `true` | When she gets serious while holding you, her fingers close around you like bars |
| Hold | `Squeeze` | `true` | Mad while holding you: she squeezes your shield until it pops (it never hurts you) |
| Feet | `Enabled` | `true` | Tickling soles and tummy |
| Free | `Enabled` / `Reach` | `true` / `0.75` | Touching in free roam, and your arm's reach |
| Free | `LobbyClimbing` / `HoldToPickupSeconds` | `true` / `1` | Some perks matter in the lobby too. Off = the lobby as the game has it |
| Free | `PickupKey` | `None` | Optional key that asks the nearest character to pick you up |
| Free | `PickupAtLevel` | `-1` | Mood (0 giggle … 4 mad) at which she picks you up in free roam; `-1` = never |
| Crouch | `Enabled` / `FootPokesPerCrouch` / `StaySeconds` | `true` / `5` / `10` | One of Akipo's reactions to sole pokes in free roam |
| Stomp | `Enabled` / `AtLevel` | `true` / `3` | Another one, from this mood on |
| Growth | `Enabled` | `true` | Some things are better found out by yourself. |
| Growth | `ThighPokesPerGrowth` / `MaxMeters` / `ShrinkDelaySeconds` / `DestroyWhenGrown` | `10` / `0` / `3` / `true` | …and these belong to it (`MaxMeters` `0` = the game's own size setting) |
| Personality | `AffectionPatience` | `1.0` | How much affection increases patience, `0` = ignore affection |
| Personality | `FondAffection` | `0.8` | Affection (0..1) from which Red enjoys chest pokes |
| Personality | `AffectionOverrideAkipo/Red/Blue` | `-1` | Test value for affection (0..1), `-1` = the game's real value |
| Talk | `Enabled` / `Chance` / `CooldownSeconds` | `true` / `0.25` / `5` | How often she answers (the first touch and a mood change always talk) |
| Talk | `WhenUIHidden` | `true` | Also talk when the level-select UI is hidden with its eye button |
| Talk | `RedJealousy` | `true` | Red has opinions about who you pat |
| Talk | `TwinsLoseYou` / `TwinsLoseYouAfterSeconds` | `true` / `45` | Stand still out of the Twins' sight for a while… |
| Talk | `TwinsBanter` / `TwinsBanterChance` / `TwinsBanterCooldownSeconds` | `true` / `0.15` / `90` | When one Twin gets really annoyed, her sister sometimes chimes in |
| Drop | `Enabled` / `MadPokesBeforeDrop` | `true` / `3` | Keep poking while she is mad and she has had enough |
| Drop | `Mode` | `Punish` | `Punish`: find out what she does. `Classic`: the old behaviour – she puts you down, and the game closes the second time |
| Drop | `ShrinkSeconds` / `ShrinkAmount` / `LaunchUp` | `60` / `0.75` / `1.5` | Punish mode tuning |
| Drop | `Gulp` | `true` | When she has had enough of you in her hand… `false` = she just puts you down |
| Drop | `QuitGame` / `DropsBeforeQuit` / `QuitDelaySeconds` | `true` / `2` / `2.5` | Classic mode: close the game on the second drop, after a short pause |
| Sound | `FaceSound` / `FootSound` / `ShoeSound` / `GlassesSound` / `BreastSound` / `HeadpatSound3` | `ItemNatureGrab` / `ItemMeatGrap` / `PlayerStepWalkway` / `ItemGlassGrab` / `Cauldron` / `PlayerStepGrass` | Sound per touch: a game sound type name, `Boop`, `Pat` or empty |
| Sound | `GulpSounds` | `PlayerDeathGore, ItemMeatGrap, ItemMeatDrop, ItemDrink, PlayerDeath` | Game sounds played one after another at the end of the above; `A\|B` picks one at random, empty = silence |
| Sound | `SpitSounds` | `ItemDrink, ItemMeatDrop` | …and the sounds of a lighter version of it |
| Sound | `SlapSound` | `Slap` | Slap sound: `Slap` (built-in), a game sound type name or empty |
| Sound | `GlassesCleanSound` / `GlassesCrackSound` | `Squeak` / `BuildingGlass` | Polishing her glasses (built-in squeak) and… a very strong poke on them |
| Sound | `TummyGrowl` / `MouthBreath` / `GrowlBreathVolume` | `true` / `true` / `0.8` | Some sounds are worth listening for. `MouthBreath` plays your own files from `sounds\breath` |
| PetYou | `Enabled` / `Jumps` / `AnimationSpeed` | `true` / `3` / `1.8` | Akipo notices you hopping about in front of her |
| PetYou | `StrokeSound` / `StrokeVolume` | `Hair` / `1` | Sound of her hand: `Hair` (built-in), a game sound type name or empty; volume `0`–`3` |
| LapYou | `Enabled` / `Crouches` / `SitSpeed` / `HopHelp` | `true` / `3` / `1.8` / `true` | …or ducking down. `HopHelp` = a jump carries you high enough |
| LapYou | `HandHeight` / `HandBack` / `FingerBend` | `0.047` / `0.03` / `1` | Where her hand is; raise `HandHeight` if it cuts into your view |
| LapHug | `Enabled` / `Strokes` / `IdleSeconds` / `HoldSeconds` | `true` / `2` / `30` / `1.5` | There is more to it (`HoldSeconds` = how long you push until you are let out, `0` = at once) |
| LapHug | `HandDistance` / `HandRaise` / `Lean` | `0.055` / `0.02` / `10` | Fine tuning; raise `HandDistance` if her hands cut into your view |
| LapSleep | `Enabled` / `StillSeconds` / `SleepSeconds` | `true` / `25` / `10` | It is comfortable there |
| FootMassage | `Enabled` / `Strokes` / `IdleSeconds` / `FootHeight` | `true` / `3` / `30` / `0.1` | Be gentle with her feet |
| AllFours | `Enabled` / `Jumps` | `true` / `6` | She also notices you elsewhere |
| AllFours | `HandBack` / `HandStrokes` / `HandSeconds` | `true` / `3` / `15` | …and returns the favour |
| Debug | `LogClicks` | `false` | Debug mode: log every click (hit body part, bones, distances), the mod's own frame times and more |
| Debug | `ShowSolidBody` | `false` | Show the free-roam collision shapes as green capsules |

## Custom sounds

Optional: create a folder under `BepInEx\plugins\LFPoke\sounds\`
and put `.ogg`/`.wav` files in it – `touch` (face), `foot` (legs and soles),
`tickle` (tummy), `boob` (chest and butt), `pat` (headpat), `slap`, `squeak` (glasses),
`stroke` (her hand stroking you), or
`level0`-`level4` (one per mood). None of these folders are needed; the mod
only creates `sounds\boob` itself when it records the cauldron sound, and
`sounds\breath` (with a short README) for your own breath sounds. Number
variations: `breath_1.ogg`, `breath_2.ogg` … – one is picked at random.

See the [README](../README.md) for what the mod does.
