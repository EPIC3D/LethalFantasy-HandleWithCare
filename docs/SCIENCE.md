# The science behind the skin – what the touches do and why

How Handle With Care decides what her skin does when you touch it. These are
simplified versions of well-known physiology, squeezed in time so they show up
during play. They give the right look and order of events, not a medical model.

## Pressing: pallor and capillary refill

Pressing skin pushes the blood out of the small vessels under it, so the spot
turns pale. When the pressure goes away, the blood flows back. In healthy skin
this takes under about 2 seconds (the *capillary refill time*).

| In game | Value | Basis |
| --- | --- | --- |
| Pale spot under a palm held still | deepens over ~1 s | blanching under pressure |
| Color comes back after you lift | ~1.2 s, up to ~3 s after a long press | normal capillary refill < 2 s, slower after longer pressure |
| After a long press | a short flush (2–6 s) once the color is back | reactive hyperaemia after released pressure |

## Rubbing: pale first, then a flush

Rubbing presses the skin too, so it turns pale first. As the blood comes back,
more of it flows in than before and the area turns red for a while
(*reactive hyperaemia*). Faster, harder rubbing gives a stronger flush.

| In game | Value |
| --- | --- |
| Pale trail behind the hands | fades within ~1.5 s |
| Flush after the pale phase | starts ~0.8 s later, builds over ~1.5 s |
| Flush strength | grows with the stroking speed; a slow stroke barely flushes |
| Fading | stays ~5 s, gone after ~15 s |
| Pressing on a flush | it fades under the hand and comes back after you lift |

## Soft and hard places

Where bone lies just under the skin (the shin, the knee, the top of the foot),
the skin can hardly be pushed in. The blood is not pushed away as much, so the
color changes less. Thighs and calves have thick soft tissue and show the most.

| Part | Softness in game |
| --- | --- |
| Thigh | 100% |
| Calf | ~90% |
| Sole | ~60% |
| Top of the foot | ~35% |
| Shin (front) | ~30% |

## A hard poke or slap: the triple response

A firm stroke or blow on the skin causes a typical three-part reaction, first
described by Thomas Lewis:

1. **Red line.** After a moment of pallor, the struck area turns red within
   about 15 seconds (the capillaries widen).
2. **Flare.** A wider, paler red spreads around it, starting within about
   30–45 seconds and spreading over the next minute or so (a nerve reflex, the
   axon reflex, widens the nearby small arteries).
3. **Wheal.** After a very hard blow, the area can swell, after about 1–3
   minutes. The mod leaves this part out.

In real life the redness can last from minutes to an hour. The mod keeps it
shorter, and starts the flare sooner:

| In game | Value |
| --- | --- |
| Pallor | ~0.5 s |
| Red mark | rises within ~1.5 s, deepens over ~8 s |
| Flare | starts after ~3 s, spreads over ~20 s, about 2.4× the mark's size |
| Mark lasts | 30–90 s (by power) |
| Flare lasts | 25–55 s (by power) |

## Sources

- Lewis, T. (1927). *The Blood Vessels of the Human Skin and Their Responses.*
  London: Shaw & Sons. The triple response: red line, flare and wheal.
- Pickard, A., Karlen, W., Ansermino, J. M. (2011). Capillary refill time: is it
  still a useful clinical sign? *Anesthesia & Analgesia*, 113(1), 120–123.
  A review of capillary refill time as a clinical sign, including the commonly
  used ~2 s limit and its weaknesses.
- Reactive hyperaemia: the extra blood flow after pressure on the skin is
  released. Described in any physiology textbook (for example, Guyton & Hall,
  *Textbook of Medical Physiology*, chapter on local blood flow control).

See the [README](../README.md) for what the mod does.
