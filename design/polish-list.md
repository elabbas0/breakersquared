# Polish list: breaker² demo

Brief: `design/game-brief.md`. Evidence: `production/qa/evidence/` (dated 2026-12-03).

## Day 1 play-through (2026-12-03): what broke and what was fixed

- [x] The day clock never ran on any map (`TimeOfDay.Running` was off in every scene): the sun stood still, the dusk text could never come, and the results card always said 0 h 00 m. Now the story runs it at 4 real minutes per game hour (`StoryDirector.MinutesPerGameHour`) from the first job to the end of the day, and stops it in the hut and once the day is done · from: day 1 play-through
- [x] On a call, the arm crossed the view (fixed at the ear earlier today), and when seated and looking aside the elbow was aimed into the chest. The elbow now aims from the chest, not the eyes · from: you said
- [ ] Money carried over from test sessions in PlayerPrefs (−2,086 at the start). Clear the save before a pitch build · from: day 1 play-through
- [ ] An automatic truck creeps at up to 13 km/h in drive with no pedal on a slope · from: day 1 play-through
- [ ] Yard offers stay on screen behind the day-results card · from: day 1 play-through
- [ ] In the orbit view the seated call pose uses the standing eye height · from: day 1 play-through
- [ ] A loose wheel and axle appeared beside the FORILLA once, after a seat change (seen in `paint-after-forilla`); not reproduced yet · from: paint check

Day 1 itself completes: hut call → mast (call rings) → bridge section sawmill→washout (bridge spans) → drums and clinic box → end call → results card, 3 stars.

## Your list (2026-12-03)

- [x] Tyres too loud on small slides on asphalt: silent below 1.8 m/s of slide, full by 7.5 m/s, on a curve (`VehicleAudio.SquealSlide`). Needs your ear · from: you said
- [x] Proper walking head bob: rise and fall twice a stride, sway once, slight nod, scaled with speed, kept in step with the feet (`PlayerRig.BobHeight`, `BobSway`, `StepLength`). Needs your feel · from: you said
- [x] Seated call elbow through the body · from: you said
- [x] Paint looks like plastic: metal flake in intact paint, higher gloss, and a lacquer coat (HDRP clear coat) that is worn off on chips, scratches, rust and mud; bare steel more metallic (`vehicle_weathering.json`: `paintMetallic`, `paintGloss`, `paintCoat`, `steelMetallic`) · from: you said
- [x] New BANZ from the four-view sheet you gave (4470 long, 2625 wheelbase, 1690 wide, 1745 high), with no badges, keeping the part names the rig needs (`tools/blender/banz_scout/`) · from: you said
- [x] Interiors: more detail; seat eye positions checked per vehicle. FORILLA: eyeball vents, dash fan, clipboard, curtains; GROG: clipboard, thermos, first-aid box, extinguisher, cloth on the bench; BANZ: new cab throughout. The BANZ dials were hidden behind the cluster face; now in front of it · from: you said
- [x] Tell-tales show their symbol (arrows, beam, oil can, battery, thermometer, P, AIR, diff lock, 4L, STOP), dark until lit, then only the symbol glows (`kz_common.icon_texture`) · from: you said
- [x] Engine bays on every vehicle: FORILLA V8 diesel and GROG air-cooled V12 under a cab engine cover that opens (ENGINE COVER), BANZ inline four under the bonnet. The engine rocks on its mounts with the revs, leans against torque and lurches as it catches or stops (`EngineShake`). Needs your feel · from: you said
- [ ] Crash physics: a light vehicle must not shove a heavy one; visible damage with soft-body dents · from: you said
