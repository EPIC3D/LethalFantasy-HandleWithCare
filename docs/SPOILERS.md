# Handle With Care – spoiler cheat sheet

> **Spoilers ahead.** Half the fun of this mod is finding things out yourself. Each section starts
> with a small hint; open the box only if you want the whole answer.

Works for Handle With Care **0.11.1** (LethalFantasy beta 1.0.3).

The same hints are in the game: look for the rose-coloured orb near the notice board in the lobby.

---

## The big picture

*Hint: it all comes down to where, and how.*

<details><summary>Show</summary>

Every touch either annoys her or does her good. The rest of the mod builds on that.

```mermaid
flowchart TD
    T(["You touch her"]) --> K{"How?"}
    K -->|"click: a poke"| P{"Does she welcome it there?"}
    K -->|"hold and stroke"| S{"Does she welcome it there?"}
    P -->|"no"| A["Annoyance goes up"]
    P -->|"yes"| J["She enjoys it"]
    S -->|"no"| A
    S -->|"yes"| J
    J --> G["Calmer, more goodwill,<br/>further up the warm-up ladder"]
    A --> M["Her mood changes:<br/>face, lines, patience"]
    M -->|"you keep going"| X["She has had enough"]
    G --> O["New things open up"]
```

What she welcomes depends on who she is:

| | Akipo | Red | Blue |
|---|---|---|---|
| Patience | normal | high | low |
| Always welcome | headpats | headpats | headpats |
| Pokes in the face | giggles, then annoyed | hardly minds | never funny |
| Tickling | laughs | laughs for a long time | not funny |
| A mistake while warming up | costs goodwill; as *Goddess* she starts over | costs goodwill | starts over |
| Full affection | twice as patient | twice as patient | softens only now |

</details>

## Reading her mood

*Hint: there is a key that shows what she thinks of you.*

<details><summary>Show</summary>

```mermaid
stateDiagram-v2
    direction LR
    state "0 – giggles" as L0
    state "1 – flustered" as L1
    state "2 – frowns" as L2
    state "3 – stop it!" as L3
    state "4 – mad" as L4
    [*] --> L0
    L0 --> L1: annoy her
    L1 --> L2: annoy her
    L2 --> L3: annoy her
    L3 --> L4: annoy her
    L4 --> L3: soothe her
    L3 --> L2: soothe her
    L2 --> L1: soothe her
    L1 --> L0: soothe her
```

- **F8** toggles the mood panel: annoyance level (0–4), goodwill (thin green line) and how far you are
  on her warm-up ladder.
- Head pats calm her down. Pats while she is already calm become **goodwill** – a buffer that soaks up
  the next few annoyances before she gets angry.
- The angrier she is, the shorter her fuse and the slower she calms down. Left alone for a minute
  she cools off by one level, but no further: the rest is up to you.
- Full in-game affection makes everyone more patient (Blue only at maximum).

</details>

## The warm-up ladder

*Hint: start where anyone would let you touch them. Then go slowly.*

<details><summary>Show</summary>

```mermaid
flowchart LR
    H["Head"] --> F["Face"] --> B["Feet or legs,<br/>and arms or tummy"] --> C["Chest"] --> U["Butt"]
```

- Each character warms up step by step: **head → face → feet/legs, arms, tummy → chest → butt**.
  Each step has to be enjoyed (gentle strokes, not pokes) before the next one is welcome.
- Her face only welcomes your hand once there is goodwill or her head came first.
- A mistake (an annoying touch) sets you back – **Blue** starts over completely, and so does Akipo when
  you chose *Goddess* as her role.
- Warmed up, chest and butt touches please her instead of annoying her.

| Last steps | Chest | Butt |
|---|---|---|
| **Red** | yes | yes |
| **Blue** | yes | no |
| **Akipo** | from affection level 7, with a title chosen | the same, only as *Goddess* or *Maiden* |

**A shortcut while she holds you:** head, face, then a few strokes on her ear, and her chest is welcome (Akipo: the same
affection and title as above).

Akipo's title also gives her a favourite spot that counts double: *Goddess* her feet, *Maiden* her face, *Caretaker* her arms and tummy.

</details>

## The twins' pendant

*Hint: their crystal pendant likes a gentle hand – just not on the pendant itself.*

<details><summary>Show</summary>

```mermaid
flowchart LR
    S(["Stroke her head, face and ear"]) -->|"one charge each"| C["Up to 3 charges"]
    C -->|"click the pendant<br/>a few times"| F["It flashes"]
    F --> H["Your shield refills"]
    F --> G["She grows a stage<br/>(up to 3)"]
    G -->|"a while later"| B["She shrinks back"]
    E["She enjoys more of your touch"] -->|"refills it"| C
```

- Caress a twin's **head, face and ear** (stroke, don't poke): each gives her pendant one charge
  (up to 3). After those, enjoying your touch keeps filling it.
- Then **click the pendant** a few times: it glows brighter, and when full it flashes – your **shield
  refills**, and she **grows** a stage (up to 3, one per charge). A while later she shrinks back.
- Her sister may comment while you charge it.

</details>

## Clothes that make way

*Hint: magic is useful for more than fighting.*

<details><summary>Show</summary>

```mermaid
flowchart LR
    C1(["1st click"]) --> CH["It charges with magic"]
    CH -->|"2nd click soon after"| V["It vanishes in a puff"]
    CH -->|"you wait"| N["The magic fades"]
    V -->|"about 30 s after you are done with her,<br/>or you leave the lobby"| B["It is back"]
```

- Click Red's **hat**, a twin's **shoes**, **coat** or **gloves**, or Akipo's **shoes** (while she just stands there): the first click charges it with magic,
  the second makes it vanish in a puff.
- Bare feet can be tickled and rubbed. Everything comes back about 30 s after you are done with her,
  and always when you leave the lobby.

</details>

## Climbing and growing

*Hint: one of the game's perks makes her feet more interesting.*

<details><summary>Show</summary>

- With the **Foot Climber** perk you can climb her in the lobby: tap **E** on her foot to climb,
  hold **E** to ask her to pick you up.
- Climbing fills her growth bar – she grows, stage by stage, and shrinks back after you let go.
- Grown (also by her pendant), her body is no longer soft with the lobby: houses break
  (they grow back after three minutes). Can be turned off: `Growth.DestroyWhenGrown`.

</details>

## Listening

*Hint: sometimes her tummy has something to say.*

<details><summary>Show</summary>

- When her tummy growls, look at it and **hold L** to put your ear on it. You hear it – and her
  heartbeat – from up close.

</details>

## Akipo's hug

*Hint: what you call her matters. So does what she wears.*

<details><summary>Show</summary>

- Her **affection title** (Maiden, Mommy, Caretaker, Goddess) changes how she reacts in her hug.
- As *Mommy*, chest pokes in her hug only make her blush – and something else happens over time.
  The effect even lasts into a mission.
- In her **nightgown**, once that has happened, a chest poke tucks you in between them. Hold **both
  mouse buttons** in there.

</details>

## Akipo's feet

*Hint: poke them often enough and she reacts. How depends on her mood.*

<details><summary>Show</summary>

What poking or tickling her feet leads to while you stand on the ground:

```mermaid
flowchart TD
    P(["You poke her foot"]) --> L{"How annoyed is she?"}
    L -->|"level 0-1"| C["Every 5th poke she crouches<br/>down to you for a moment"]
    L -->|"level 2"| N["She frowns"]
    L -->|"level 3 or higher"| S["She stomps her foot"]
```

</details>

## Akipo's turn

*Hint: in the lobby, get her attention. Hop – and mind which side of her you are on.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    A(["Get Akipo's attention"]) --> F["In front of her"]
    A --> B["Behind her"]
    A --> T["At her foot"]
    F -->|"jump 3 times"| Q0["She asks: headpats or her lap?"]
    Q0 -->|"nod"| P["She crouches and pats your head"]
    Q0 -->|"nod"| L["She sits down: jump into her lap"]
    B -->|"jump 6 times"| Q["Down on all fours"]
    T -->|"stroke her bare foot 3 times"| M["She holds it out: foot massage"]
    L -->|"stroke her belly"| L1["She hugs you.<br/>Push outward to get out"]
    L -->|"touch her belly 3 times,<br/>then hold L"| L2["You listen to her tummy"]
    L -->|"keep still"| L3["You doze off"]
    Q -->|"stroke her hand"| Q1["She strokes your head"]
    Q -->|"hold on to a foot"| Q2["She lifts it with you"]
    Q -->|"climb on her back"| Q3["Stroke it for a while: she grows,<br/>stage by stage. Or pat her head"]
    Q -->|"make her really cross"| Q4["She gets up, and won't do it again<br/>until she is completely calm"]
```

All of this works in lobby free roam, without a menu. You can always move; walk away and she goes
back to normal. She must not be annoyed with you.

- **Ask her:** jump **3 times** close in front of her. She offers headpats or her lap, in random order. **Nod** (look down and
  up a few times) for yes; **shake your head** (left and right) and she offers the other one.
  With `[Ask] Enabled = false` she doesn't ask: 3 jumps = headpats, 3 crouches = her lap.
- **Headpat:** she crouches down and pats your head.
- **Lap:** she sits down. Jump into her lap and she caresses you.
  - Stroke her belly and she **hugs** you. Push outward for a moment to get out.
  - Poke or stroke her belly 3 times, then **L** to listen. Keep still long enough and you doze off.
- **Foot massage:** stroke her bare foot gently 3 times and she holds it out for you.
- **On all fours:** jump **6 times** close **behind** her. Again, or walk away, and she gets up.
  - Stroke one of her hands: she strokes your head.
  - Hold on to a foot: she lifts it with you. Keep holding the right one for more.
  - Climb on her back and stroke it for a while: she grows, stage by stage (up to six). Or pat her head from up there.
  - If she can see you she sometimes asks you something. Nod, or shake your head.
  - Make her really cross and she gets up – in front of her, you get flicked away. She won't do it
    again until you calm her down completely.

</details>

## Making up

*Hint: she is cross, and you hop in front of her anyway?*

<details><summary>Show</summary>

She tosses her head away from you. A little cross (level 2), she hears you out after the third hop; at level 3 and 4 there is no
talking to her. Sometimes she asks by herself whether you did it on purpose. You answer with your view:

| Answer | What you do |
|---|---|
| **Yes** | look down and up a few times |
| **No** | look left and right a few times |
| **Sorry** | hang your head: look down, away from her face, for about a second |
| **"Wasn't me"** | look up and away; you start whistling, and she sees through you |
| **Stare** | look into her eyes and do nothing until her patience runs out |

```mermaid
flowchart TD
    H(["You hop in front of her"]) --> V["She tosses her head away"]
    V --> C{"How annoyed is she?"}
    C -->|"level 2, 3rd hop"| P["She hears you out"]
    C -->|"level 3-4"| X["No talking to her:<br/>leave her in peace"]
    P -->|"sorry, or nod"| G["Forgiven: one level calmer"]
    P -->|"whistle"| W["Half a level calmer"]
    G --> K{"The next 30 seconds"}
    W --> K
    K -->|"you behave"| OK["All is well"]
    K -->|"you annoy her"| BR["Worse than it was"]
```

And when she asks by herself:

```mermaid
flowchart TD
    Q(["Are you doing this on purpose?"]) --> A{"Your answer"}
    A -->|"no, or sorry"| N["One level calmer"]
    A -->|"whistle"| W["Half a level calmer"]
    A -->|"yes"| F(["Do you really think it's funny?"])
    F -->|"no"| L["One level calmer"]
    F -->|"yes"| E["One level angrier"]
```

If your answer calmed her down, keep your word for 30 seconds. Annoy her before that and it is worse than it was.

</details>

## Walking with Akipo

*Hint: she would come along, if only you pointed.*

<details><summary>Show</summary>

```mermaid
flowchart LR
    G(["The walk key: G"]) -->|"once, looking somewhere"| W["She walks there"]
    G -->|"once, at her or at yourself"| C["She comes to you"]
    G -->|"twice"| F["She follows you"]
    F -->|"twice again"| S["She stops following"]
    G -->|"hold"| H["She goes back to her place"]
```

- **G**: she walks where you look. At her or at yourself: she comes to you. **G twice**: she follows you, until you press it
  twice again. **Hold G**: she goes back to her place.
- In her hand, **E** puts you back on the ground.

</details>

## The glowing stone

*Hint: round and round its sign. Mind the direction.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    S(["Rub the glowing stone, round its sign"]) -->|"against the clock"| T["Akipo is small until midnight"]
    S -->|"with the clock"| R["Everything is put right"]
    T -->|"G at her"| C["In your arms"]
    T -->|"G twice"| F["She follows you"]
    T -->|"stay near a twin with her"| P["The twin may pick her up"]
    T -->|"a bottle"| B["See: Bottles, barrels and notes"]
    C -->|"put her on a bed"| Z["She lies down and sleeps"]
    Z -->|"take her up again"| Z2["She sleeps on in your arms,<br/>and on another bed"]
    Z -->|"E, in a double bed"| D["You lie down beside her"]
    T -->|"midnight, or rub it again"| N["She grows back:<br/>put her down and stand aside"]
```

- **Against the clock:** Akipo is small until midnight. Rub it again to end it early. She gets restless before she grows back:
  put her down in time and stand aside.
- **With the clock:** everything is put right: her own size, and no bottle works on her any more.

Small Akipo:

- **G** at her takes her in your arms and puts her down again; **G twice** and she follows you.
- Pat her head. Stay near a twin with her, and the twin may pick her up.
- Take no notice of her for a while: she asks, crosses her arms, then pushes you or throws something, and sulks in the end. Turn to
  her, or stroke her head, and all is well.
- She goes for walks; walk beside her for a while and she has something to say. Nod or shake your head when she asks you something.
- Her shoulders can be stroked, too.
- She opens doors, looks into houses, gets thirsty and curious, and helps herself to what stands about.
- Put her on a bed and she lies down. Asleep, she can be taken up and laid on another bed; put her on her feet and she wakes.
- In a double bed, lie down beside her (**E**), or sit down with her on the edge first and wait for her question.

</details>

## Bottles, barrels and notes

*Hint: every kind of bottle does something of its own. Whoever left them wrote it down – more or less.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    E(["E: take a bottle"]) --> W{"Who is it for?"}
    W -->|"small Akipo"| S["Give it to her: she drinks it"]
    W -->|"small Akipo, in your arms"| P["Pour it over her: works stronger"]
    W -->|"Akipo at her usual size"| B["Pour up to 3 into an open barrel"]
    S --> K{"Does she know it?"}
    K -->|"not yet, or she likes it"| Y["It works"]
    K -->|"she doesn't care for it"| N["She may turn it down"]
    K -->|"the 3rd within minutes"| N2["Too many, unless she likes it"]
    Y -->|"pat her while it works"| L["She grows fond of it"]
    B --> M{"What is in it?"}
    M -->|"two kinds"| M1["They work together"]
    M -->|"the same again"| M2["Stronger"]
    M -->|"growing and shrinking"| M3["They undo each other"]
    B -->|"set it down before her"| D["She drinks it"]
    B -->|"she sleeps on the ground"| D2["Pour it into her mouth"]
    B -->|"small Akipo"| D3["She fits into it"]
```

- **E** takes a bottle (it is in your item bar) and gives it to small Akipo. With her in your arms, **E** pours it over her: that
  works stronger.
- The books and scrolls (**E**) are notes on the bottles.
- She learns what each one does, and may turn down what she doesn't care for. Pat her while one works and she grows fond of it.
  A third within a few minutes is too many, unless she likes it. One she can't stand at all she may take from you and smash.
- **Barrels:** for Akipo at her usual size. Pour up to three bottles into an open barrel (**E**), carry it to her and set it down.
  Two kinds work together, the same one again makes it stronger; growing and shrinking undo each other.
- Small Akipo fits *into* a barrel.
- While big Akipo sleeps on the ground, a barrel can be poured into her mouth.

| Mix | What happens |
|---|---|
| **growing + love** (small) | she comes after you, takes you up and doesn't put you down |
| **love**, in a barrel (big) | the same, on her palms |
| **love + sneezing** | the sneeze makes you tiny, and she carries you about |
| **love + sleepy** | she looks for a bed and wants you beside her |
| **rainbow** | she dances. Big, the ground shakes |
| **rainbow + glowing** | small fireworks out of her hair |
| **growing + hiccups** | every hiccup leaves her a little bigger |
| **green + brown**, in a barrel (big) | her sole itches. **Nod**: a game of tag. **Shake your head**: she steps on you; jump quickly to wriggle free |
| **brown**, in a barrel (big) | full of energy, she jumps for joy. One bottle: on the spot. Two: also from place to place, onto a house, or towards you. Three: and a great crash at the end. Don't stand right under her feet |
| **2 x shrinking**, poured into her mouth asleep | she becomes small and sleeps on |

</details>

## Big Akipo

*Hint: some things get better with more of it.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    A(["Growing, in a barrel"]) -->|"one bottle"| B["Big for a minute and a half"]
    A -->|"three bottles"| M["Big until midnight"]
    B --> D{"What now?"}
    M --> D
    D -->|"E at her foot, or G at the stone"| P["Up on her palms"]
    P -->|"jump"| P1["She puts you down"]
    D -->|"G at a house"| H["She stomps it"]
    D -->|"G twice at a house, really big"| H2["She picks it up"]
    D -->|"you stand behind her"| T["She trips now and then. Timber!"]
    S(["Small Akipo: one growing bottle"]) --> S3["About three metres tall for a while:<br/>she can carry you"]
    U(["Usual size: one shrinking bottle, in a barrel"]) --> S3
```

- **Growing**, in a barrel for Akipo at her usual size: big for a minute and a half. Three of them in one barrel: until midnight.
- **Growing** for small Akipo, a single bottle: she is about three metres tall for a while, and can carry you. One **shrinking**
  bottle in a barrel for big Akipo takes her to the same size.
- Growing poured over her while she is tiny on your palm, or small Akipo put into a barrel with two of them: she grows until
  midnight, stage by stage. Have some room around you.
- At about three metres she kneels down with you if you stay near, and helps herself to bottles. After a **yellow** or **brown** one she
  comes and tosses you into the air; jump when you have had enough.
- At her foot **E**, or **G** at the stone: she takes you up on her palms. Jump and she puts you down.
- **G** at a house: she goes there and stomps it. Really big, **G twice**: she picks it up.
- She trips now and then. Don't stand behind her.

</details>

## Noon, evening, night

*Hint: Akipo is on her feet all day.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    D(["What time is it?"]) -->|"noon or evening"| S["Akipo sits down now and then"]
    S -->|"hop"| S1["She asks, then: into her lap"]
    D -->|"late at night"| N["Akipo sleeps on the ground"]
    N -->|"stroke her, climb about on her"| N1["She sleeps on"]
    N -->|"a few pokes"| N2["She only opens her eyes"]
    N -->|"tickle her, poke her eye, or G"| N3["She gets up"]
    N -->|"she lies on her back: E on her"| N4["You sleep there, too"]
    D -->|"night"| T["The twins nod off where they sit"]
    T -->|"touch"| T1["Awake again"]
```

- At noon and in the evening Akipo sits down now and then: hop into her lap, she asks first. Late at night she lies down and sleeps.
- A caress doesn't wake her, nor does climbing about on her. A few pokes only open her eyes; tickling or an eye poke gets her up,
  and so does **G**. Lying on her back, she is a bed for you, too (**E**).
- The twins nod off at night where they sit. A touch wakes them.
- On New Year's Eve (by your computer's clock) there are fireworks, from the lobby's midnight till dawn.

</details>

## Red's legs

*Hint: some places are off limits. She will tell you – once.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    S(["Shoes off"]) -->|"hold the left button<br/>on her toes"| U["She lifts that leg with you on it"]
    S -->|"massage both feet"| T1["Then both lower legs"]
    T1 --> T2["She trusts you"]
    T2 -->|"walk in between"| O["She opens her legs a little"]
    O -->|"stroke both thighs"| O1["She praises you"]
    O -->|"touch her between the legs"| W1["1st time: a sharp warning"]
    W1 -->|"again"| W2["Her thighs close on you<br/>and drain your shield"]
    W2 -->|"keep still"| W3["She lets go"]
    W2 -->|"touch her again"| W4["They snap shut"]
```

She sits with her legs out. Magic her shoes off first, and don't annoy her.

- **Leg lift:** hold the **left** button on her **toes** (not the sole) for a few seconds: she slowly lifts
  that leg with you hanging on. Let go and you drop.
- **Trust:** massage both her feet, then both lower legs. Now walk in between her legs and she opens them
  a little. Annoy her and the trust is gone.
- Touch Red between her legs: the first time is a sharp warning.
- Again: her thighs close on you and slowly drain your shield – keep still and she lets go.
- Touch her again while she holds you: she snaps them shut. With a shield you fly; without one…

</details>

## Her lips

*Hint: linger.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    L(["Your hand stays on her lips"]) --> F{"Does she like you?<br/>(goodwill or warm-up, not annoyed)"}
    F -->|"no"| W["A sharp warning"]
    W -->|"you go on"| X["She flicks you away"]
    F -->|"yes"| O["She opens her mouth"]
    O -->|"you stay"| T["She catches your hand and pulls you in"]
    O -->|"you leave"| E["She closes it again"]
    T -->|"click to struggle"| D["She pulls you closer each time"]
    D -->|"12 clicks"| R["She lets you go"]
```

- **Twins only.** Keep your hand on a twin's lips: she opens her mouth, and after a moment she catches
  your hand and pulls you in. **Click** to struggle; she pulls you back in, closer each time, and her
  sister has a word about it. Enough struggling and she lets go.
- Only if she likes you (goodwill / warm-up). A stranger gets a warning first – and then a push.
- Mad and still poking? Her mouth may have other plans. The first time is only a warning.

</details>

## Red's chest

*Hint: Red is proud of what she has. Stand on it and jump.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    B(["You bounce on Red's chest"]) --> F{"Does she like you?<br/>(goodwill or warm-up, not annoyed)"}
    F -->|"yes"| H["Higher with every landing"]
    H -->|"every 12 bounces"| G["She grows a stage (up to 3)"]
    H -->|"sometimes"| S["You drop in between them:<br/>Space to wriggle free"]
    F -->|"no"| W["She frowns, then warns you"]
    W -->|"you go on"| T["Time-out in between them"]
    T -->|"keep still"| M["She lets you off"]
    T -->|"squirm"| T2["It takes longer"]
    T -->|"hammer away"| P["Your shield pops:<br/>her final warning"]
    P -->|"keep still"| M
    P -->|"move"| K["Crushed: back to the lobby"]
    M -->|"do it again"| X["She flicks you away"]
```

- On Red's chest, **Space** bounces you – higher with every landing, until you fly. **Crouch** (Ctrl)
  to slow down and stop.
- Every 12 bounces her pendant fills and she grows a stage (up to 3).
- Sometimes you land in between them. It's dark, and nobody notices you are gone – press **Space** to
  wriggle until someone does.
- **Only if she likes you.** Uninvited, she frowns at you for a few bounces – then catches you in
  between them for a time-out. Keep still: squirming makes it longer, hammering away at her makes it
  much worse. After her final warning, don't move at all. Do it again after she let you off, and she
  flicks you away.

</details>

## Between sisters

*Hint: the twins notice what you do with the other one.*

<details><summary>Show</summary>

The twins notice what you do with the other one.

```mermaid
flowchart LR
    A(["You pat Blue's head"]) --> A1["Red gets jealous"]
    A1 -->|"then you pat Red"| A2["She welcomes you back"]
    B(["You tickle Blue's soles"]) --> B1["Now and then Red teases her"]
    C(["You really annoy one"]) --> C1["Sometimes her sister chimes in"]
    D(["You stand still, out of their sight"]) -->|"about 45 s"| D1["They wonder where you went"]
```

</details>

## Pushing your luck

*Hint: mad means mad.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    M(["Level 4, and you keep poking"]) --> W{"Where are you?"}
    W -->|"in her hand"| Q["She squeezes your shield<br/>until it pops"]
    Q --> G{"Has she warned you before?"}
    G -->|"no"| G1["Into her mouth – and out again.<br/>Only a warning"]
    G -->|"yes"| G2["This time she means it.<br/>Back to the lobby"]
    W -->|"on the ground"| R{"How often has this happened?"}
    R -->|"first time"| R1["A scare; Akipo stomps her foot"]
    R -->|"again"| R2["She shrinks you for a minute"]
    R2 -->|"and again while tiny"| R3["She flicks you away"]
```

- Keep poking her while she is mad and she puts you away – how, depends on who she is and on the
  drop mode in the config (`Classic` can close the game on purpose – save first).
- Red likes a thigh squeeze, Akipo an angry stomp, a tiny player gets flicked away.

</details>

---

Muffled voices in the snug moments need [LethalFantasy-TTS](https://github.com/EPIC3D/LethalFantasy-TTS) 0.5.2 or newer.
