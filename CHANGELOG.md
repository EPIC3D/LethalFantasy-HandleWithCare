# Changelog

## 0.11.1

Tested against LethalFantasy beta 1.0.3.

> **Your settings are kept, in a file with a new name.** `com.epicopy.lfpoke.cfg` is now
> `HandleWithCare.cfg` (in `BepInEx\config`). The mod renames it by itself at the first start,
> along with the two files that remember what you have found. There is nothing for you to do.

Akipo has been given more of a mind of her own, at every size.

### New

- **Small Akipo** goes for walks and rather takes the paths than squeezing along the walls. Walk with her
  for a while.
- She asks you things now and then, and **your nod or shake of the head counts** in more places.
- She has many new gestures, and shows more of what she thinks.
- Take no notice of her for long, and she lets you know. In more ways than one.
- A bottle she really can't stand may not stay in your hand.
- When she is sleepy she looks for a bed upstairs as well, or in the next house. Without one she makes do.
- There is somewhere new to stroke her.
- **In between small and big** she is no longer just passing the time: she sits down with you, looks at
  things, helps herself to bottles, and with the right one in her she gets playful.
- **At her usual size**, called away from her place and left alone, she finds something to do and makes her
  own way home. (Setting `Lobby.OwnWay`.)
- One kind of bottle does something quite different to her when it comes in a **barrel**. How many you pour
  in matters. Keep an eye on her feet.

### Fixed

- Three sleepy bottles in a barrel: she yawned on and on and never lay down.
- Some beds could not be used: she was put down on the floor beside them.
- Small Akipo no longer gets stuck between barrels, crates and tables, at a twin's foot, or at the bottom of
  some stairs. If there is no way home at all, she gets there anyhow.
- She no longer walks up onto beds, or reaches for a twin through a wall.
- She no longer goes from one visit to the twins straight to the next.
- Her head no longer trembles when you pick her up right after she has become small.
- Shrinking back to her usual size could play the growing animation. After growing on all fours it now has
  its sound and sparkles, too.
- Big Akipo's dance: you are only pushed away right beside her foot.
- In the hug, voices are muffled only once it is completely dark.
- A small hitch every few seconds when she wanted something she could not reach is gone.

### Good to know

- 14 more animations are in the mod (63 now), again based on Adobe Mixamo. See the notes in the README.
- Coming from 0.10.0 or older? Please read the note on updating at 0.11.0 below, too.

## 0.11.0 – until midnight

Tested against LethalFantasy beta 1.0.3.

> **⚠ Updating from 0.10.0 or older? The folder and the DLL have a new name.**
>
> - Old: `BepInEx\plugins\LFPoke\LFPoke.dll`
> - New: `BepInEx\plugins\HandleWithCare\HandleWithCare.dll`
>
> **Please delete the old `LFPoke` folder**, with the game closed. If you put your own sounds into its
> `sounds` folder, move that folder into `HandleWithCare` first. Your settings are kept.
>
> **Using my other mods, too?** They have been updated to go with this version. If you use one of
> these, please install its new version as well:
>
> - [Gamepad](https://github.com/EPIC3D/LethalFantasy-Gamepad) 0.1.1
> - [TTS](https://github.com/EPIC3D/LethalFantasy-TTS) 0.5.3
> - [SimHub Haptics](https://github.com/EPIC3D/LethalFantasy-SimHub-Haptics) 1.3.1
> - [Virtual Reality](https://github.com/EPIC3D/LethalFantasy-VirtualReality) 0.1.2

The biggest update so far. The village in the lobby turns out to be more than a backdrop, and
Akipo turns out to have a life of her own in it.

**The year-end release.** The first version came out on 22 November; five weeks later this is the
13th. Between them they hold **54 things to discover** in the lobby, more than half of them new in
this one, along with 11 kinds of bottles and 49 new animations. A rose-coloured orb in the lobby keeps count.
Thank you for playing, and a happy new year!

As always, this list only says where to look. The answers are in the orb, and all of them in the
[spoiler cheat sheet](docs/SPOILERS.md), which has new diagrams for all of this.

### A village to look around in

- **The rose-coloured orb** near the notice board has a page for each of the 54 discoveries: a hint for
  what you have not found yet, an explanation for what you have. It remembers what you found.
- **The notice board** can be read. So can the books and scrolls lying about. Whoever wrote them knew
  something, though not everything.
- **The glowing stone** likes to be rubbed. It matters which way, and it is not something to do in passing.
- **Bottles, cups, food:** what used to be decoration can be taken. It goes into the game's own item bar,
  each with its own picture.
- **The water barrels** can be carried, too. They hold more than water, if you help a little.
- Broken houses grow back after three minutes.

### Talking without a voice

- Akipo notices when you want something, tries to work out what, and **asks**. You answer with your
  head: up and down, or left and right. There are a few more answers than yes and no.
- When she is **cross** with you, every hop gets a reaction you can see. She can be talked round,
  if it isn't too bad yet. Give your word, and better keep it.
- She asks on other occasions as well: where you stand, how you like it, whether you two should rest.

### Akipo on the move

- **Point somewhere and press G:** you whistle, and she comes, goes there or follows you. She finds her way
  between the houses and turns on her own feet.
- Point at something other than the ground and she may take you at your word.
- **In her hand, E puts you back on the ground.**

### Small and big

- Some things look different from down there, others from up there. There is a good deal to do at
  either end, and somebody to do it with.
- She can be good company at any size: she looks around, gets curious, thirsty or bored, has her own
  ideas about where to go, and sometimes helps herself to things.
- The twins have opinions about all of this. And hands.
- Standing on somebody's palm is no waiting room any more.

### Eleven kinds of bottles

- Every kind does something of its own, and what it does depends on who gets it, and how.
- Two at once can be something else altogether. Some mixes are lovely, some are loud, and at least one
  is best answered with care.
- Akipo **remembers** what she liked and what she didn't. She may say no.
- None of it lasts longer than a minute and a half. Well, almost none.

### The day has hours now

- Akipo is on her feet all day. Look in on her at noon, in the evening and late at night.
- The twins get tired as well, and are not at their most attentive then.
- The people who lived here left their beds behind. Nobody has to be alone at night.
- A gentle hand doesn't wake anybody. A rude one does.
- **On New Year's Eve**, be in the lobby after dark.

### Small things that make her more alive

- On all fours, her eyes and her face are with you now, not only her head. Some places there like to be
  stroked for longer.
- You feel her weight: a little shake for each knee as she kneels or sits down, bits of ground falling
  from her soles, softer ground where she is soft.
- Her body gives way to gravity when she lies down, too.
- When she would like more, or rather not, her feet can say so as well.

### Good to know

- Ducking down in front of Akipo no longer has a meaning of its own: hop, and she asks what you
  would like. `[Ask] Enabled = false` brings the old way back.
- `HopHelp` moved from `[LapYou]` to `[Lobby]` and is a number now (`0` = off). If you had switched
  it off, please do so again.
- What you do with **E** also works with the game's own interact key, if you have changed it, and with
  its gamepad button (not tested with a real controller yet).
- 49 new animations are in the mod, based on Adobe Mixamo: walking and turning, sitting, lying down
  and sleeping, looking around, waving and other gestures. See the notes in the README.
- New settings for nearly all of it, so you can switch off what you don't like:
  [docs/CONFIGURATION.md](docs/CONFIGURATION.md).
- This is a lot of new things at once. If something looks odd or gets stuck, please tell me what you
  were doing. Loading the lobby again usually helps.

### Fixes and polish

- Faces no longer get stuck after a reaction, and scenes that are cut short end properly.
- Shorter hitches when you enter the lobby and touch somebody for the first time: the mod prepares
  itself while you come in.
- If a game update breaks one part of the mod, the other parts keep working.
- On a fresh install the recorded sounds are all saved the first time, and nothing stays silent until then.
- Key prompts look like the game's own and no longer get in each other's way.
- The help texts and the settings list say what the mod really does.

## 0.10.0 – her turn

Tested against LethalFantasy beta 1.0.3.

So far you did all the touching. Akipo thinks that is a little unfair.

**New, if you look for it**

- Akipo notices when you hop around at her feet, or duck down in front of her. In the lobby,
  without any menu – and you stay free to move and leave whenever you like.
- Her lap is a good place to stay. Be kind to her belly, listen, and don't be in a hurry to get up.
- Be gentle with her feet and she may ask for more.
- She doesn't mind getting down to your level. It depends on where you stand. Look around, there is
  more than one place that likes a gentle hand – and she can return the favour.
- What you call her changes what she says.
- The twins are no longer the only ones whose shoes can make way.
- As always: annoy her and it's over, until you make it up to her.

**Fixes and polish**

- Lighter on your PC: finding what your hand is on, and her skin giving way under it, take much less work.
- Shoes are shoes again: some of Akipo's footwear was ticklish.

**Good to know**

- Nothing else is needed for any of this. If [Manabound](https://github.com/EPIC3D/LethalFantasy-Manabound)
  is installed too, the two mods keep out of each other's way.
- The mod now contains three of the game's own animation clips; see the notes in the README.
- New settings for all of it: [docs/CONFIGURATION.md](docs/CONFIGURATION.md).

## 0.9.0 – something you might like

Tested against LethalFantasy beta 1.0.3.

Closer, bouncier, and a little less forgiving to strangers.

**Something you might like**

- Her lips are not only for looking at. Linger there, and mind your hand.
  (Inspired by IwillSunder's "Something you might like Part 5" –
  [patreon.com/cw/Iwillsunder](https://www.patreon.com/cw/Iwillsunder).)
- Some cushions are better than others. Red's are springy – if she allows it. Her pendant keeps count.
- Like their hats, the twins' shoes, coats and gloves can make way for a moment. Be persistent.
- What goes up must come down – not always where you planned. If you end up somewhere snug,
  nobody may notice you are gone. Let them know.
- Not every invitation is open to strangers. Earn her trust first, or learn why you should have.
  Patience is a virtue; so is keeping still.
- Big enough, and a careless body is no longer gentle with the lobby.

**Fixes and polish**

- The 3D hands sit better: shoulders below your eyes instead of at your ears, the palm centred on
  your cursor, the right way round, and fingers curl around what they touch instead of passing
  through it. In free roam they follow your cursor off her face and down her neck. Arms no longer
  show where they shouldn't.
- Her lips are found on her face itself, so touching them is more precise. In free roam her head no
  longer pushes you away before you reach them.
- In free roam she no longer nods, leans or turns into your hand – that is for when she holds you.
  While your hands are on her face, no idle animation starts underneath them.
- Garments that step aside stay away while you are busy with her, come back where they belong,
  respect an outfit you change meanwhile, and never follow you into a mission. Bare feet stay solid,
  and your hand no longer slips through shoes that are back on.
- Busy moments no longer overlap: one thing at a time.

**Works best with**

- [LethalFantasy-TTS](https://github.com/EPIC3D/LethalFantasy-TTS) **0.5.2 or newer** for the full experience:
  voices now sound muffled in the snug moments. Older TTS versions still work, just without that.

## 0.8.1 – softer landings

Tested against LethalFantasy beta 1.0.3.

Mostly polish and fixes after 0.8.0 – plus a few new secrets for the patient.

**New, if you look for it**

- Red has opinions about her shoes. And about you hanging on to her foot.
- Some places are warmer, and louder, than they look. Listen closely.
- What she wears matters more than before. Not every outfit allows everything.
- When she is done with you, she will tell you – in her own words.

**Fixes and polish**

- Darkening effects no longer cover the dialogue text or the pause menu
  (better for anyone playing without voices).
- In someone's hand you can only reach the one who holds you, not her sister
  in the background. No touching from across the room either.
- Scenes no longer overlap or start on top of each other, and no longer carry
  over into the next lobby visit.
- An annoyed character no longer forgives you just because you changed position.
- Blushing builds up and fades more naturally.
- Skirts are solid again.
- Faces no longer get stuck on an old expression after a conversation.
- No fake blink while her eyes are already closed in a laugh.
- Shoes stay off as long as they should.
- Fewer stuck states, steadier camera, safer error handling, and better
  performance while touching legs.
- Less per-frame work, for smoother frames.

## 0.8.0 – closer still

Tested against LethalFantasy beta 1.0.3.

This one is big – and most of it is not written down here on purpose.
Akipo and the Twins have a lot more to show, but only to those who take their
time. Be gentle, be patient, pay attention to how they react… and try things.

**Moods**

- They remember: annoyance settles more slowly, quick bursts of clicks count
  less, and the angrier she is, the shorter her fuse.
- Goodwill: be nice while she is already calm and it carries you a little
  further. Some caresses only work once she trusts you a bit.
- Little head gestures: a wary lean, a "no no", a happy "yes yes"… and an
  answer of sorts when you linger.
- Each of them warms up to you in her own way, step by step. Listen for the
  chime – it means you did something right.

**In her hand**

- Lie still for a while and she will notice.
- Push your luck and her fingers close around you – or squeeze.
- The Twins comment on each other now and then.
- There is more to her chest than poking. Much more. Earn it.

**Her body**

- Her skin answers your touch better: flushes, a soft rim where you press,
  and the scene's light respected.
- Some places are ticklish. Some are… off limits – she will warn you once.
- Her tummy has something to say. Maybe get closer and listen.
- The Twins' pendants are more than jewellery.

**Settings**

- New: `[Hold] IdleReactions`, `FingerCage`, `Squeeze`, `[Talk] TwinsBanter…`,
  `[Chest] FondPokesInARow` / `FondForgetSeconds`, `[Sound] TummyGrowl`,
  `MouthBreath`, `GrowlBreathVolume`, `[Debug] ShowSolidBody`. See
  [docs/CONFIGURATION.md](docs/CONFIGURATION.md).
- Optional: put your own breath sounds into `sounds\breath`.

**Under the hood**

- The code is split into smaller files.
- Fixes for the camera, the dialogue box (half see-through while your hands are
  busy) and the 3D hands on moving breasts.

## 0.7.0 – hands on

Tested against LethalFantasy beta 1.0.3.

All of this applies to Akipo and both Twins, each in her own way.

**Your hands (free roam)**

- Walk up to one of them and your own 3D hands reach out: stroking, rubbing and
  massaging legs, arms, tummy, back and head.
- Left and right click are your left and right hand: on the chest and butt you
  poke with your fists, taking turns. Hold both buttons for a massage.
- Wind up a poke for an open-palm slap.
- Soft skin gives way under your palms, and bare skin pales and flushes where
  you press it (stockings and socks cover it).
- Climbing one of them, one hand holds on while the other one works.
- Don't like it? `[Hands] Hands3D` brings back the classic 2D hand icon,
  `[Hands] SkinDent` turns the dent off.

**Akipo and the Twins**

- Chest and butt are off limits in free roam – stroking them annoys them like
  a poke would. Arms, tummy and back are fine… up to a point (Blue).
- Eye pokes hurt first, for everyone; then they stay cross for a long while,
  and the poked eye keeps blinking.
- Glasses follow the outfit: Red can wear them too, Blue can take hers off.
  A knock on them just makes them blink.
- Red is still a flirt, but no longer endlessly patient – and she warns you
  before she gets serious.
- The mouth scene got a little more… atmospheric. And the first time one of
  them has had enough of you, she may give you one more chance.

**Fixes**

- Shrunk and climbing: the hands reach again, and climbing hops are scaled to
  your size.
- Taps on eyes, glasses and lips work right after stroking a face.
- Faster: meshes, eyes and the characters in a scene are looked up once, not
  every frame, and are refreshed when an outfit changes.

## 0.6.1 – fixes

Tested against LethalFantasy beta 1.0.3.

- The camera tricks (chest glance, the lips scene's zoom) stay where they
  belong: only while she holds you, no longer in free roam.
- The hidden lobby feature works again – it just wants a gentler touch now.

## 0.6.0 – closer

Tested against LethalFantasy beta 1.0.3.

**Touch**

- Keep teasing her lips and see how far she takes it.
- The camera follows your hand: it glances where you poke her chest, looks up
  while you pat her in the hug, and towards her toes during the foot massage.
- Her hug has a few new things to find – with both hands.
- Slow headpats can make her doze off. She notices when you stop.
- Legs and soles can be stroked up and down too.
- Eye pokes really annoy her now.
- In the hug she answers to what you are to her (the game's affection title),
  and her heart races when you poke her chest.

**Lobby**

- While you are tiny or climbing her, your pokes add up faster – and she
  flicks you away instead of the usual answer.
- The Twins can get rough with you; Akipo may have something to say about it.

**Punishment**

- When she has had enough of you in her hand, she may not just put you down
  (`[Drop] Gulp`).
- Being picked up brings you back to your normal size.

**Fixes**

- The Twins wait a while after you touch them before they fidget again.
- Faces and the camera no longer get stuck after some interrupted scenes.

## 0.5.0 – cuddles

Tested against LethalFantasy beta 1.0.3.

**Touch**

- Headpats by stroking: hold the mouse on her head and move it left and right.
  She leans into your hand – and the slower you go, the more she enjoys it.
- Her face can be caressed the same way (cheeks, chin – try a little lower);
  a quick click is still a poke.
- Her soles too: fast strokes tickle, slow ones are something else.
- Power pokes: hold the mouse on her chest or butt and let go – the longer you
  wind up, the stronger it gets (your class matters). The same works on eyes.
- Eye pokes make her flinch away. Blue's glasses can be polished.
- Little hearts while she enjoys it.

**Talk**

- The Twins have more to say to each other – and about who you pay attention to.
- Every line reviewed again: three lines the game no longer has were removed,
  misfits replaced with better ones, a few new reactions added.
- She talks a little less often (`[Talk] Chance` 0.25, `CooldownSeconds` 5),
  and not at all while she dozes off.

**Fixes**

- Being tiny no longer gets you stuck on the characters' feet.
- After she shrinks back, her footsteps sound her size again.

## 0.4.0 – Secret, punishments, more reactions

Tested against LethalFantasy beta 1.0.3.

**Lobby**

- With a specific minor perk chosen, there is a new hidden feature.
- Akipo has a few new reactions when you tease her feet.

**Punishment**

- The punishment has changed, with measurable consequences.
  (`[Drop] Mode = Classic` brings back the old one.)
- She no longer picks you up when you tease her in free roam
  (`[Free] PickupAtLevel`, now off by default).
- Her anger fades more slowly (`[Mood] CalmDownDelay` / `CalmDownPerSecond`).

**Reactions**

- Akipo reacts to what she wears on her feet.
- Open footwear (heels, slippers, geta, pokkuri) leaves the top of her foot
  ticklable – from above, not from the sole side.
- Tolerance scale toned down: Red +0.5, Blue -0.5 (was +1 / -1).

## 0.3.0 – real hitboxes, more places, more to say

Tested against LethalFantasy beta 1.0.3.

**Hitbox and places**

- New hitbox: the character's own 3D model. A click is tested against her current
  pose, and the bones that move the hit spot decide the body part. Exact in every
  camera view and pose (level-select tabs, Twins, hug, lap, foot massage), for
  Akipo, Red and Blue alike – no more hand-placed circles or zone settings.
- New body parts: eyes, mouth, soles, tummy, legs (shin/thigh) and – for the
  Twins – the butt (also through the coat/skirt). The breast that was actually
  hit is the one that jiggles; a butt pinch jiggles the pinched side.
- Hair above the eyes counts as the top of the head (headpat); hair in front of
  the face below the eyes counts as the face.
- Akipo's poses: after the hug, lap and foot massage (with the level select open)
  she can be touched too – hug: face, eyes, mouth, headpat, chest; lap: chest and
  tummy; foot massage: soles only.
- Free roam in the lobby: when nobody holds you, every character within arm's
  reach can be touched (`[Free] Reach`, measured from your body). Tease her up to
  the "stop it" mood and she picks you up (`PickupAtLevel`); the "E" pickup stays
  instant.
- Shoes block the sole tickle (the game's own footwear state; bare feet and socks
  are ticklish), a gravel step sound plays instead. Blue's glasses protect her
  eyes (a glass "tink" instead).

**Characters**

- Tolerance scale: Akipo neutral, Red +1 (tolerant, forgiving), Blue -1. Blue
  dislikes every touch except headpats; affection only softens her at its maximum.
- Red: butt pinches are flirty only briefly. Blue: never giggles, tickling is never
  funny to her.
- Eye pokes hurt (a "hurt" face, three times as annoying); mouth pokes make Akipo
  and Blue blush and Red flirt.

**Lines**

- All line sets reviewed per character and situation; misfits removed, many new
  ones added (around 330 lines), with own sets for eyes, mouth, butt, tickling,
  foot jokes, shin/thigh (Akipo's shrine-blessing lines) and the two drop rounds:
  Akipo is hurt and disappointed the first time and harsh the second time.
- A character never says the same line twice in a row.
- The first touch after a quiet moment always gets an answer, tickles always talk.
- `[Talk] WhenUIHidden`: lines also play when the level-select UI is hidden with
  its eye button (on by default; off = no lines and no dialogue start sound then).

**Sounds**

- Face poke: picking up regular food; legs and soles: picking up heavy food;
  shoe: a gravel step; glasses: glass; chest and butt: the cauldron "bloop";
  headpat: a grass rustle. Optional own sounds in `sounds\touch`, `foot`, `tickle`.
- A short pause after her last line before the game closes
  (`[Drop] QuitDelaySeconds`).

**Removed**

- The old hand-placed zone settings (face radius, breast/cleavage/limit offsets,
  headpat oval) – the 3D model hitbox replaces them.

## 0.2.0 – personalities and affection

Tested against LethalFantasy beta 1.0.3.

- Each character tolerates pokes in her own way:
  - **Akipo** (young, innocent, shy): very embarrassed by chest pokes and annoyed
    quickly; headpats calm her the most.
  - **Red** (extroverted, vain, flirty): face pokes barely bother her, chest pokes
    keep her teasing and smug for a long time – and once she is fond of you she
    enjoys them instead of getting annoyed.
  - **Blue** (introverted): loses patience faster, is startled and then coldly
    annoyed by chest pokes; headpats work less on her.
- The game's own **affection** progress makes everyone more patient: at full
  affection a poke annoys her half as much and she calms down twice as fast
  (`[Personality] AffectionPatience`, `FondAffection`).
- Test override per character (`AffectionOverrideAkipo/Red/Blue`, `-1` = the
  game's real value), e.g. for the Twins before their affection has grown.
- More line variety for all three characters (Red especially: flirty, vain and
  teasing lines; Akipo: shy reactions; Blue: quiet, reserved ones).

## 0.1.0 – first release

Tested against LethalFantasy beta 1.0.3.

- Poke the face or chest, or pat the head of Akipo, Red or Blue while she holds
  you in the lobby.
- Five escalating moods (giggle, flustered, smug, frown, mad) using the game's
  dialogue-portrait faces on the 3D model, with existing game lines per character
  (voiced if LethalFantasy-TTS is installed).
- Chest pokes: each side separately; only the poked side jiggles, pushed from
  the player's direction (the game's own breast physics).
- Headpats make her happy and calm her down.
- Keep poking while she is mad and she puts you down (back to the lobby); the
  second time she closes the game.
- Sounds from the game: the cauldron "bloop" for chest pokes (recorded once on
  the player's own PC after the first level), a grass rustle for headpats.
- All zones scale with the screen resolution; everything is configurable.
