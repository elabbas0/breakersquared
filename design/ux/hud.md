# HUD and interaction design — breaker²

Written to the Claude-Code-Game-Studios `ux-design` layout (HUD mode) and its `ui-code` rules.
Implementation: `Assets/_Project/Scripts/Vehicle/Runtime/UI/` (`BreakerHud`, `VehicleInteractions`, `UiStrings`,
`UiTheme`), `Hauler/VehicleParts.cs`, commands in `HaulerDriverInput.Command`.

## 1. Philosophy

The world is the interface. Nothing sits on screen until it is useful: things you can use carry a small mark, and
the mark opens into a tag when you point at it. Flat black panels, white capitals, one bright accent, thin lines,
square corners (the look of Watch Dogs 2's world prompts). Driving information appears only while seated.

## 2. Information inventory

| Information | Shown | Where |
|---|---|---|
| Usable things nearby | always, as marks | in the world |
| Name, state and actions of the thing pointed at | on focus | tag beside it |
| Speed, gear, gearbox mode, engine speed | seated | bottom right |
| What is switched on (ignition, park brake, low range, diff lock, lights, main beam, indicators, wipers, low air) | seated | tag row under the speed |
| Tyre pressures and CTIS mode | while the system works, 4 s after a change | bottom left |
| Clock | 2 s after the time is changed | top centre |
| Two-player status and controls | F1 | top left |
| Key reminders | on foot / seated | bottom centre, dim |

## 3. Layout zones

    +--------------------------------------------------------------+
    | [two players, F1]            [clock]                         |
    |                                                              |
    |              o--\__[ TAG: NAME / STATE / LMB .. RMB .. ]     |
    |                 (world marks anywhere)                       |
    |                                                              |
    | [tyres]                                    [GEAR]  [SPEED]   |
    |                 [key reminders]            ----rev band----  |
    |                                            MODE  [tags ...]  |
    +--------------------------------------------------------------+

The middle 40 % of the screen holds nothing but world marks and the pointer dot.

## 4. Elements

**World mark.** A 4 px square on its corner at every usable point in range (7 m outside, 1.9 m inside); fades with
distance; red and dim when it cannot be used. Display only.

**Callout** (the focused mark). Ring on the object with three turning arcs, a leader line out on the diagonal then
level, and the tag: accent bar, name, state, then one row per action — key cap, verb, and the keyboard key that
does the same in brackets. Opens in 0.14 s. Focus = the usable mark nearest the pointer within 120 px outside,
64 px inside. The pointer is the middle of the screen, or the mouse while **ALT** is held.

* Left button = first action. Right button = second action.
* A point with a hold action (ignition: click = key, hold = starter) fills its arcs while held; the hold begins
  after 0.22 s.
* Outside: driver's door (LMB drive, RMB open/close), passenger door (LMB ride), bonnet, tailgate, barn doors,
  roof hatch. Inside: ignition, lights, indicators, hazards, wipers, gearbox, gearbox mode, transfer case,
  parking brake, cab light, tyre pressure, door (get out).

**Driving cluster.** Gear in a white block, speed in large figures, a thin rev band with a red mark at the
governor, the gearbox mode, and a row of tags that fill when the thing is on. Fades in on sitting down.

**Tyre panel.** Mode, target and a bar per wheel; a flat tyre is red and also says FLAT.

**Two-player panel.** Host with Steam, host directly, address and join, invite, leave; who sits where.

## 5. States by context

| Context | World marks | Cluster | Hints |
|---|---|---|---|
| On foot | exterior points | hidden | on-foot keys |
| Driver | interior points | shown | seated keys |
| Passenger | door and shared points only | shown | seated keys |
| Outside view (Tab) | none | shown | none |
| Two-player panel open | none | hidden | none; pointer free |

## 6. Input

Every action has a mouse route and a keyboard route, and they run through the same request
(`VehicleCommand`, `PlayerRig.Enter/Leave`, `VehicleParts.Toggle`). The interface never changes game state
itself. Gamepad keeps its existing bindings for driving; the callouts are not yet reachable from a gamepad
(open item).

## 7. Accessibility

* `UiTheme.TextScale` 0.8–1.6 on every text size; `UiTheme.ReducedMotion` removes the turning arcs and the tag's
  slide (things only fade); `UiTheme.HighContrast` gives opaque panels and a yellow accent. All three are stored in
  PlayerPrefs. There is no settings screen for them yet (open item).
* State is never colour alone: every state is also a word (ON, LOCKED, FLAT, OCCUPIED).
* All text comes from `UiStrings`; nothing is written into a screen.

## 8. Tuning knobs

`BreakerHud.ExteriorRange`, `InteriorRange`, `FocusRadius`, `HoldDelay`; `VehicleParts.SwingTime`; colours and
sizes in `UiTheme`.

## 9. Acceptance criteria

- [ ] Walking up to a truck shows marks on both doors and on each part that opens; pointing at one opens its tag.
- [ ] LMB on the driver's door seats you; RMB swings the door; F still takes the nearest seat.
- [ ] Seated, pointing at the ignition: click turns the key, holding cranks the engine; I and T still work.
- [ ] Every interior point's bracketed key does what the mouse does.
- [ ] Holding ALT frees the pointer without turning the view; releasing it gives the view back.
- [ ] Nothing but marks and the dot in the middle 40 % of the screen while driving.
- [ ] Text stays inside its panels at TextScale 1.6 and at 1280 x 720.

## 10. Open items

* None of this has been run in the Unity editor yet: layout, hit distances and the theme import need a first pass.
* Interior points are placed near each control from the bones the model has. FORILLA has stalk bones; GROG and
  BANZ place most points relative to the steering wheel and gear lever.
* UI sounds (focus tick, confirm) are not wired; they should go through the vehicle audio buses.
* No gamepad route to the callouts; no settings screen; opened parts are not sent to the other player.
