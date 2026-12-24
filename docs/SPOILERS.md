# Handle With Care – spoiler cheat sheet

> **Spoilers ahead.** Half the fun of this mod is finding things out yourself. Each section starts
> with a small hint; open the box only if you want the whole answer.

Works for Handle With Care **0.10.0** (LethalFantasy beta 1.0.3).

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
- The angrier she is, the shorter her fuse and the slower she calms down. Leave her alone and she cools
  off by one level a minute.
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
  (they come back on reload). Can be turned off: `Growth.DestroyWhenGrown`.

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

*Hint: in the lobby, get her attention. Hop, or duck – and mind which side of her you are on.*

<details><summary>Show</summary>

```mermaid
flowchart TD
    A(["Get Akipo's attention"]) --> F["In front of her"]
    A --> B["Behind her"]
    A --> T["At her foot"]
    F -->|"jump 3 times"| P["She crouches and pats your head"]
    F -->|"crouch 3 times"| L["She sits down: jump into her lap"]
    B -->|"jump 6 times"| Q["Down on all fours"]
    T -->|"stroke her bare foot 3 times"| M["She holds it out: foot massage"]
    L -->|"stroke her belly"| L1["She hugs you.<br/>Push outward to get out"]
    L -->|"touch her belly 3 times,<br/>then hold L"| L2["You listen to her tummy"]
    L -->|"keep still"| L3["You doze off"]
    Q -->|"stroke her hand"| Q1["She strokes your head"]
    Q -->|"hold on to a foot"| Q2["She lifts it with you"]
    Q -->|"climb on her back"| Q3["Stroke it, or pat her head"]
    Q -->|"make her really cross"| Q4["She gets up, and won't do it again<br/>until she is completely calm"]
```

All of this works in lobby free roam, without a menu. You can always move; walk away and she goes
back to normal. She must not be annoyed with you.

- **Headpat:** jump **3 times** close in front of her: she crouches down and pats your head.
- **Lap:** **crouch 3 times** close in front of her: she sits down. Jump into her lap and she caresses you.
  - Stroke her belly and she **hugs** you. Push outward for a moment to get out.
  - Poke or stroke her belly 3 times, then **L** to listen. Keep still long enough and you doze off.
- **Foot massage:** stroke her bare foot gently 3 times and she holds it out for you.
- **On all fours:** jump **6 times** close **behind** her. Again, or walk away, and she gets up.
  - Stroke one of her hands: she strokes your head.
  - Hold on to a foot: she lifts it with you. Keep holding the right one for more.
  - Climb on her back and stroke it, for a while; or pat her head from up there.
  - Make her really cross and she gets up – in front of her, you get flicked away. She won't do it
    again until you calm her down completely.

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
