# The phone in the hand, and the vitals panel

Brief for `Phone`, `PhoneHandset` and the panel drawn by `PlayerNeeds`. Checked by pictures of the running game
(`perl tools/checkbuild/unity.pl play`, `game phone out`, `gameshot …`).

## 1. What was wrong (seen in play, 2026-12-02)

- On a call the handset stood at the "ear": a blurred slab over the right third of the view.
- The screen could not be read: anything that close to the eyes was smeared by motion blur, and the glass
  reflected the sky.
- There was nothing to do with it: it showed one page and took no input.
- It followed the camera even when the camera stood outside the body, and the arm reached after it.
- The vitals panel only appeared when something was already low, so it looked as if there was none.

## 2. Purpose

The phone is the game's notebook and its only line to the dispatcher. The player must be able to: read what was
sent, see what is left to do today, ring Marta when lost, and light the way with it. All of it on the handset's
own screen, none of it on the HUD. The vitals panel is the one place the body's numbers are always readable.

## 3. How it is held

| State | Where the handset is | The right arm |
|---|---|---|
| Put away | not drawn | free |
| Glance (ringing, a text just in) | low right, tilted to the eyes, 4–7 s | holds it |
| Read (phone key) | in front of the eyes, slightly right, sharp | holds it: palm behind, thumb on the right edge |
| On a call | at the ear: out of sight in first person | raised to the head |
| Torch on, put away | low right, top pointing ahead | holds it |

While it is in view nothing blurs it: motion blur and depth of field are off for as long as it is up.
With the camera outside the body (developer's view) it is not drawn at all.

## 4. What is on it

Top line always: the time, an envelope if something is unread, the bars. Bottom line always: what the two
buttons do now.

```
HOME            MESSAGES        MESSAGE         TODAY
> MESSAGES  2   > M BRIDGE OUT  BRIDGE OUT.     [X] UP TO THE MAST
  TODAY           M SECTION IS  VILLAGE CUT     [ ] SECTION TO THE
  CALL MARTA      MISSED CALL   OFF ...             WASHOUT
  TORCH    OFF                                  [ ] DRUMS TO VILLAGE
OPEN      AWAY  OPEN      BACK  DOWN      BACK            BACK
```

- **Messages**: every text that has come in, newest first, unread ones marked. Opening one marks it read.
- **Today**: the day's list, ticked as it is done.
- **Call Marta**: needs a bar. Rings out for a moment, then she says what is next on the list.
- **Torch**: a small lamp at the top of the handset. It stays on when the phone is lowered.

## 5. Keys

| Does | Key | Mouse |
|---|---|---|
| Take out / put away / answer | phone key (P) | |
| Up / down | Page Up / Page Down | wheel |
| Open | Enter | left button |
| Back (from home: put away) | Delete | right button |

All through `Controls`, so they can be rebound. Taking it out with something unread opens that message.

## 6. Vitals panel

Top right, always there while needs are on: pulse, body temperature, three bars (food, water, warmth), what is
carried (tea, sandwiches) with their keys, and a line of words when something is wrong. Bars turn amber under
30 % and red under 15 %.

## 7. Checks

- [x] Phone out: the whole handset is in view, sharp, and the home page can be read.
- [ ] Wheel moves the mark; left button opens; right button goes back; from home it puts the phone away. (Open and
      back were pressed through the remote and work; the mouse and the keys themselves have not been tried by hand.)
- [x] A text arriving brings it up for a glance and shows in Messages as unread.
- [ ] Call Marta with a bar: she answers with the next thing on the list. With none: NO SIGNAL. (Not yet run.)
- [x] On a call nothing covers the view.
- [x] Torch lights the ground ahead at night, in hand or lowered.
- [x] The hand sits behind the handset with the thumb on its edge, not floating under it.
- [x] Camera outside the body: no handset, arm at rest.
- [x] Vitals panel is visible from the first second, with three bars.

## 8. The vitals panel as a monitor (second pass)

Asked for: more fun. It was three white bars and two numbers. It becomes a small bedside monitor, alive in
proportion to the body it reads:

- **A heart trace** runs across the top, a beat for every beat, faster and taller with effort, amber then red as
  the pulse climbs. The heart beside the number swells on each one.
- **Three gauges with a picture each** (a loaf, a drop, a flame) and ten pips. The flame flickers; when cold it
  gutters. A gauge that has just been filled (tea, stew, a sandwich) jumps.
- **Low is loud:** under 30 % a gauge is amber, under 15 % red and its picture blinks.
- **Cold shakes it:** the whole panel trembles with the shiver.
- The numbers stay: pulse and body temperature, and what is carried with its keys.

- [x] The trace moves and the heart beats from the first second.
- [x] Each gauge has its picture and ten pips; values set low turn amber, then red and blinking.
- [ ] With warmth low the panel trembles and the flame gutters. (In the code; a still picture cannot show it.)

## 9. The handset's shape (third pass)

Asked for: a mid-2000s steel candybar as the reference (44 × 106 × 12 mm, a 2-inch portrait screen in a black
glass panel over the top half, a square rocker with a soft key and a call or end key either side, the number
keys in one flush block). Built to those proportions from our own boxes, with no maker's name on it; nobody
else's model is in the game. The dot screen turned portrait with it: 108 × 144 dots, 17 letters across,
13 lines.

The screen is lit from behind by its own picture, the same on the screen at noon, at midnight and under the
hut lamp (the saved material had been marked see-through and had no backlight picture switched on, which is why
the first screens were washed out or dim).

- [x] Reads as that kind of phone: steel body, glass top, green and red keys, flush keypad.
- [x] The screen is as readable in sunlight, in the hut and at night (seen 2026-12-02, three pictures).

## 10. Where it is held, and its face (fourth pass, from play the same evening)

What came back from play, in order, and what was settled:

- *"Too white; do something about the edges and buttons"*, then *"not too square and rocky"*, with a photograph
  of the reference. The body is a slab with round corners and its whole face is painted, not built of boxes:
  brushed steel, a rounded black glass panel holding the earpiece, the screen, a rounded rocker and four small
  keys with coloured marks, and a rounded block of flush number keys printed in blue. No maker's name.
- *"Held way too high seen by another or in the shadow; wrists lock, elbows move oddly."* It is held at the
  chest, not before the face. The elbow hangs from the body (it had been steered from the eyes, so it swung with
  every look up or down), and the handset rides on the shoulder's own movement so the arm keeps its shape.
- *"Not readable"*, then *"can't see the keypad"*. Letters are larger (84 × 112 dots, 13 across, 9 lines).
- *"Looking down should be ours, not forced."* Nothing turns the head. The phone stays at the chest relative to
  the body: looking ahead, its top shows at the bottom of the view; look down and all of it is there. While the
  eyes are on it the view narrows onto it, so it reads in a small window too. Walking, it is carried lower.

- [x] Looking ahead with the phone out: its top is at the bottom of the view, nothing else changes.
- [x] Looking down at it: the whole handset with its keypad, and the home page can be read.
- [x] From the side, standing and walking: held in front of the chest, forearm up, elbow down.
- [x] The last few centimetres lower: looked at again, from above and from the side.
- [ ] In the cab: where it sits against the wheel and the dashboard has not been looked at.

## 11. Mouse on the phone, and the monitor as live traces (2026-12-03)

- **Mouse:** while the phone is out it owns the mouse. One wheel notch moves one line, whatever size the platform
  reports a notch as; a touchpad moves at most one line every 0.08 s. Left button opens, right button goes back,
  and from home the right button puts the phone away. While the phone is out, those buttons don't also act on
  world callouts, and the wheel doesn't zoom the outside camera.
- **Vitals:** replaced by `design/quick-specs/vitals-trace-monitor-2026-12-03.md`, a dark monitor with three glowing
  traces into a scan bar. Each trace is a chart of a real value: HEART is the beat at the real rate, TEMP is body
  °C over the last 2½ minutes (dashed mark at 36°), and the bottom row is FOOD and WATER over the same minutes. The
  heart icon pumps itself. The status sticker and the accent edge are gone.

- [x] Monitor seen full, cold and low, and after a refill (the lines step up). No random wiggle on any trace.
- [ ] The phone's wheel and buttons tried by hand with a real mouse (the code paths compile; not pressed yet).
