# Handle With Care – how Akipo's lobby conversations work

> **Spoilers ahead.** These diagrams give away everything about hopping, questions and sulking. For hints first,
> see the [spoiler cheat sheet](SPOILERS.md).

Describes the **next version** (not released yet). Everything here is Akipo, in the lobby, while you walk about freely.
Numbers are the defaults; distances are in units of her hip height.

- [Overview: what a hop does](#overview-what-a-hop-does)
- [Asking for headpats or her lap](#asking-for-headpats-or-her-lap)
- [How you answer](#how-you-answer)
- [When she is cross](#when-she-is-cross)
- ["Are you doing this on purpose?"](#are-you-doing-this-on-purpose)
- [Your word counts](#your-word-counts)
- [Teasing questions on all fours](#teasing-questions-on-all-fours)
- [Her shoes](#her-shoes)
- [Did it work, or is she ignoring me?](#did-it-work-or-is-she-ignoring-me)

## Overview: what a hop does

Where you stand and how she feels decide what your hops mean.

```mermaid
flowchart TD
    H(["You hop near Akipo"]) --> W{"Where are you?"}
    W -->|"in front of her"| M{"How annoyed is she?"}
    W -->|"close behind her"| B{"How annoyed is she?"}
    M -->|"level 0-1"| Q["She tries to understand you<br/>3 hops: she asks a question"]
    M -->|"level 2"| S2["A little cross<br/>3 hops: a chance to make up"]
    M -->|"level 3-4"| S3["Really cross<br/>no peace now"]
    B -->|"level 0-1"| F["6 hops: down on all fours"]
    B -->|"level 2-4"| N["Nothing, or a refusal if you just<br/>made her get up from all fours"]
```

The annoyance level is the number on the mood panel (**F8**).

## Asking for headpats or her lap

```mermaid
flowchart TD
    A(["1st hop"]) --> L["She looks at you"]
    L -->|"2nd hop, within 4 s"| T["She tilts her head"]
    T -->|"3rd hop, within 4 s"| Q1["She offers headpats or her lap<br/>(random)"]
    Q1 -->|"nod"| Y["Her shoes vanish,<br/>she crouches or sits down"]
    Q1 -->|"shake your head"| Q2["She offers the other one"]
    Q2 -->|"nod"| Y
    Q2 -->|"shake your head"| O["Not interested? That's okay!"]
    Q1 -->|"no answer for 14 s"| E["She lets it go"]
    Q2 -->|"no answer for 14 s"| E
    Y -->|"walk away"| U["She stands up again"]
```

- Stand close (within 1.0) and face her.
- While she waits, she nods herself now and then: that is how you answer.
- Turning your back on her ends it at any point.

## How you answer

You answer with your view. Nod and shake work everywhere; the other three only in the conversations below.

| Answer | What you do |
|---|---|
| **Yes** | look down and up a few times |
| **No** | look left and right a few times |
| **Sorry** | hang your head: look down, away from her face, for about a second |
| **"Wasn't me"** | look up and away; you start whistling, and she hears you out |
| **Stare** | look into her eyes and do nothing else until her patience runs out (10 s) |

## When she is cross

Every hop in front of her gets a visible answer: the anger mark pops up and she tosses her head away.

```mermaid
flowchart TD
    H(["Hop in front of her<br/>(level 2 or higher)"]) --> V["Anger mark on her face,<br/>she tosses her head away from you"]
    V --> C{"3rd hop or later?"}
    C -->|"no"| K["She stays turned away<br/>(about 5 s after your last hop)"]
    C -->|"yes"| L{"How annoyed?"}
    L -->|"level 2, no such talk<br/>in the last 60 s"| P["I want to forgive you again,<br/>but you're making it hard"]
    L -->|"level 3-4, or too soon"| X["I said give me a moment!<br/>(at most every 12 s)"]
    X --> K
    P --> R{"Your answer"}
    R -->|"sorry or nod"| G["Forgiven: one level calmer"]
    R -->|"whistle"| W["She sees through you:<br/>half a level calmer"]
    R -->|"stare"| I["Are you even listening to me?"]
    R -->|"shake your head"| K
```

- She notices these hops from a little further off (within 1.6).
- During an idle animation you only get the anger mark.
- Hops alone never make her angrier.
- Once she has calmed down to level 1, she looks at you: *"Fine… I'll let you off the hook"*. From then on hops ask for things again.

## "Are you doing this on purpose?"

She may ask this by herself, shortly after you annoyed her to level 2 and stopped.

```mermaid
flowchart TD
    Q(["Are you doing this on purpose?"]) --> A{"Your answer"}
    A -->|"shake your head"| N["She believes you:<br/>one level calmer"]
    A -->|"sorry"| S["Thank you!<br/>One level calmer, likes you more"]
    A -->|"whistle"| W["I'm starting to think you are:<br/>half a level calmer"]
    A -->|"stare"| T["Are you even listening to me?"]
    A -->|"nod"| F(["Do you really think it's funny?"])
    F -->|"shake your head"| L["It means a lot that you listened:<br/>one level calmer"]
    F -->|"nod"| E["Enough:<br/>one level angrier"]
    F -->|"sorry, whistle or stare"| O["As for the first question"]
```

No answer at all changes nothing.

## Your word counts

Whenever an answer calmed her down in the two conversations above, she remembers it for 30 seconds.

```mermaid
stateDiagram-v2
    state "You gave your word" as Given
    state "All is well" as Kept
    state "You broke your word" as Broken
    [*] --> Given: no, sorry or whistle
    Given --> Kept: 30 s without annoying her
    Given --> Broken: you annoy her again
    Broken --> [*]: one level angrier than after your answer, goodwill gone
    Kept --> [*]
```

## Teasing questions on all fours

If she can see you, she sometimes asks something like *"Enjoying the view?"* instead of just talking.

```mermaid
flowchart LR
    Q(["Enjoying the view?"]) --> A{"Your answer"}
    A -->|"nod, sorry or stare"| G["She likes it:<br/>goodwill and hearts"]
    A -->|"whistle"| W["She can tell:<br/>a little goodwill"]
    A -->|"shake your head"| N["A surprised face,<br/>no hard feelings"]
    A -->|"nothing"| Z["Nothing happens"]
```

At level 3 she has had enough and stands up.

## Her shoes

```mermaid
flowchart TD
    C(["Two quick clicks on a shoe"]) --> S{"Is she still?"}
    S -->|"yes"| V["Both shoes vanish,<br/>stockings stay on"]
    S -->|"idle animation"| W["The shoes glint and wait,<br/>up to 30 s"]
    W -->|"she stands still"| V
    P(["She is about to crouch, sit<br/>or go down on all fours"]) --> V
    V --> B["Back once she stands and<br/>your hands have left her alone for a while"]
```

`[Lobby] ShoesOffForPoses = false` keeps them on for the poses.

## Did it work, or is she ignoring me?

| You see | It means |
|---|---|
| She looks at you, then tilts her head | She noticed; go on hopping |
| Anger mark and a toss of her head | She noticed, but she is cross |
| Nothing at all in front of her | You are too far away, have your back to her, or (in a good mood) she is in the middle of an idle animation |
| Nothing at all behind her | She is cross, too far away, or in the middle of something |

With `[Debug] LogClicks = true` the log (`BepInEx/LogOutput.log`) shows what she noticed: lines with `[PetYou]`, `[Ask]`, `[Talk]` and `[Sulk]`.
