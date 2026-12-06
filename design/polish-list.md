# Polish list: breaker²

Brief: `design/game-brief.md`. Evidence: `production/qa/evidence/` (dated 2026-12-03).

## Day 1 play-through (2026-12-03): what broke and what was fixed

- [x] The day clock never ran on any map (`TimeOfDay.Running` was off in every scene): the sun stood still, the dusk text could never come, and the results card always said 0 h 00 m. Now the story runs it at 4 real minutes per game hour (`StoryDirector.MinutesPerGameHour`) from the first job to the end of the day, and stops it in the hut and once the day is done · from: day 1 play-through
- [x] On a call, the arm crossed the view (fixed at the ear earlier today), and when seated and looking aside the elbow was aimed into the chest. The elbow now aims from the chest, not the eyes · from: you said
- [x] Money carried over from test sessions in PlayerPrefs (−2,086 at the start). NEW GAME now clears the demo map's save (money, runs, known sites, story and its flags, needs) before loading it (`DeliveryGame.ClearSave`) · from: day 1 play-through
- [x] An automatic truck creeps at up to 13 km/h in drive with no pedal on a slope. Stopped in R or D with no pedal, the service brake now holds it at 0.4 until the throttle is pressed (`HaulerDriverInput.StandstillHold`, `StandstillBelow`); checked uphill and after coasting to a stop (`standstill-hold-2026-12-03.png`) · from: day 1 play-through
- [x] Yard offers stay on screen behind the day-results card: the job panel and compass now hide while the card is up (`DayResults.Open`, `results-card-hides-job-hud-2026-12-03.png`) · from: day 1 play-through
- [x] In the orbit view the seated call pose uses the standing eye height: the ear is now found from the body's own head (`PlayerBody.HeadEye`); standing call pose checked from outside (`call-pose-outside-2026-12-03.png`) · from: day 1 play-through
- [ ] A loose wheel and axle appeared beside the FORILLA once, after a seat change (seen in `paint-after-forilla`); not reproduced yet · from: paint check
- [x] A long destination in a yard offer ran into its pay ("1.5 KM E+1,560"): the line now wraps under the name and keeps distance and tonnage whole · from: day 1 screenshots
- [ ] On a call the hand is at the ear but the handset itself is not drawn there, so from outside (or to the other player) the hand is empty · from: call pose check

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
- [x] Crash physics: a light vehicle must not shove a heavy one; visible damage with soft-body dents · from: you said · done: shove measured as plausible (BANZ at 10 m/s moves a braked GROG 0.5 m), dents, broken lamps, crash sound and driver jolt per design/quick-specs/crash-damage-2026-12-03.md; evidence crash-*-2026-12-03.png
- [x] After the first call players did not know where to go: the next place was hidden (the line went after 9 s, the mast was not on the compass) · from: you said · done: the story always names a place, marked as a diamond on the compass, with a line under it that stays (with distance and direction), FOR MARTA on her loads, a reminder text after 4 min with no progress; design/quick-specs/story-wayfinding-2026-12-03.md, evidence story-*-2026-12-03.png
- [ ] The 4-minute reminder text was not seen in play (built, not waited out) · from: story wayfinding check
- [ ] The engine sound banks (the sounds-v1 zip) have no licence on record: confirm the right to ship them publicly · from: release check of 2026-12-06
- [ ] steam_appid.txt is 480, Steam's test id: leave it out of the itch.io build · from: release check of 2026-12-06
- [ ] The itch.io upload pushes build/Demo whole, including breaker2_BurstDebugInformation_DoNotShip: leave that folder out · from: release check of 2026-12-06
- [ ] Two-player co-op of day 1 has never run between two PCs · from: release check of 2026-12-06
- [ ] The editor paused once on a NullReferenceException in PlayerBody.Plan (PlayerBody.cs:779) as play started · from: release check of 2026-12-06
- [ ] Play day 1 through again after the off-road change: every stage reachable by road, the yards and the washout driving normally · from: release check of 2026-12-06
- [ ] build/Demo is older than commit 8f654a2 (handling, off-road, mirrors): rebuild it · from: release check of 2026-12-06
- [ ] Version is 0.1.0 with no demo-v tag; BUTLER_API_KEY and the Unity licence secrets are not yet in GitHub · from: release check of 2026-12-06
- [ ] Launch checks: a clean Windows machine without Unity, a controller-only play-through, Alt-Tab and resolution changes, a save surviving an update · from: release check of 2026-12-06
