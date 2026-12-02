# The walk, and the hand on the phone

Brief for the procedural body (`PlayerBody`). Checked frame by frame from pictures of the running game, taken
from the side with the camera stood off (`unity.pl play`, `game orbit on …`, `game move 1 0`, `gameshot …`).

## 1. What was wrong (seen in play, 2026-12-02)

- **Walk:** a step of over a metre at walking pace, so both legs were straight at once and opened like scissors;
  the hips did not drop, the knees did not bend, the arms hung and barely swung.
- **Grip:** the arm reached for a point under the phone and the hand kept whatever turn the forearm gave it:
  fingers splayed beside the handset or closed in a fist across its keys.

## 2. What it should look like

- **Walk:** a step of about 0.75 m at 1.8 m/s and about 1.1 m at a run. The hips ride lower while walking, so the
  leg that takes the weight is bent; the swinging foot is lifted clear, toe down as it leaves and up as it lands.
  Arms swing against the legs from the first step, elbows a little bent, more so at a run. The body bobs twice
  a stride and the chest turns against the hips.
- **Grip:** the palm lies flat against the back of the handset, the fingers go up and to the left behind it and
  bend round its left edge at the middle joint, the thumb lies along the right edge. Nothing covers the screen.
  The forearm does most of the turning over, as it does at the wheel.

## 3. Checks

- [x] Side view, walking: at no frame are both knees locked; the rear heel lifts before the front foot lands.
- [x] Side view, walking: the arms can be seen ahead of and behind the body in different frames.
- [x] Side view, running: longer step, forward lean, elbows bent.
- [x] Phone out: fingertips show at the left edge only, the thumb at the right, the screen clear.
- [ ] Standing turn and walking backwards look right. (Not looked at in this pass.)
- [ ] The other player's body seen walking. (Needs the two-machine test.)

## 4. Skin

The model's skin was pale with a sheen: under the hut lamp or a cold sky the hands in front of the eyes went
white, like gloves. It is a weathered outdoor tone now, darker, redder and matt (`PlayerBody.Weather`).

- [x] Hands holding the phone read as skin in daylight (seen 2026-12-02).
- [x] Under the hut lamp they are tan, not white.

## 5. The hand and the phone move as one, and fingers stop at its surface (second pass)

Reported from play: walking, the hand bobbed while the phone hung still in the air, and the fingers still passed
through the handset.

- **One thing, not two.** The arm was solved before the phone had been moved for the frame, so the hand was
  always a frame behind it. Now the phone moves first and the arm is solved again onto it in the same frame
  (`PlayerBody.SolveHold`). The phone itself takes up the walk: it dips twice a stride and sways once, by a
  centimetre or so, with the body's own step.
- **Fingers close until they touch.** No fixed angles. The handset is a box; each finger starts straight and each
  joint in turn, from the knuckle out, bends in small steps until any part of the finger beyond it would enter the
  box, and stops there. The palm is laid a finger's thickness clear of the back. The thumb closes the same way.

- [x] Walking with the phone out: hand and handset stay together in every frame. (Three frames looked at.)
- [x] No finger or thumb passes through the handset; fingertips rest on its edge or face.
