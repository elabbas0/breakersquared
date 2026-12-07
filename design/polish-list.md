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
- [ ] See the ending in play: results card → fade → credits with the FMOD logo → a key → main menu → NEW GAME works; Escape does not open the pause menu over it; engine sound fades with it (`game ending`); screenshot to evidence · from: built without the editor, 2026-12-06
- [ ] See glass break and parts come off in play: a 7 m/s corner hit breaks only the nearby glass, a 9 m/s side hit takes off that mirror, a 3 m/s knock does nothing, wheels roll over fallen parts without bumping (`game smash <m/s> [x y z]`); screenshots to evidence · from: built without the editor, 2026-12-06
- [ ] Credits name the maker as "elabbas0" (`Assets/Resources/Credits/credits.txt`): change it if you want another name there · from: built without the editor, 2026-12-06
- [ ] Co-op: glass and fallen parts are each machine's own; what one player sees fall the other may not · from: ending-and-breakage spec

## Play test of 2026-12-06 (design/quick-specs/playtest-fixes-2026-12-06.md; built, not yet played again)

- [x] Render scaling chosen by the graphics level: now its own RENDER SCALE setting, default 100 % · from: you said
- [x] Shadows cut off in a ring round the player when scaled down: longer shadow range on the lower levels, fading out at the edge · from: you said
- [x] The vehicles won't stop: stronger brakes on all three, the pedal floored in 0.45 s · from: you said
- [x] Tyre screech too loud: 10 dB quieter · from: you said
- [x] Nothing heard on a call: the caller babbles in the earpiece under the subtitles · from: you said
- [x] Lost at the bridge: the guide line no longer leads over the missing span, and in a place the line says what to do there · from: you said

## Later the same day: map, shadows, fog (design/quick-specs/phone-map-and-low-end-shadows-2026-12-06.md; built, not yet played)

- [x] Dark blotches on open ground on the low graphics level (screenshot): 32-bit shadow depth, a bigger near shadow slice, the sun's normal bias by level · from: you said
- [x] Scrap the road line: GuidePath, its material and texture removed · from: you said
- [x] A map on the phone: Phone > MAP, retro green dots, roads, known yards, the way to the place, zoom 250 m / 600 m / 1.5 km / ALL, all read from the scene's roads and yards · from: you said
- [x] Fog to cut the draw distance: 900 m / 1 500 m / 2 400 m by level, fog closing in before it at every height · from: you said
- [ ] See the map in play: the arrow turns and moves, the way avoids the broken bridge, the zoom steps; screenshot to evidence · from: built without the editor, 2026-12-06
- [ ] Re-run `bake-roads` in the editor so the map knows tracks from metalled roads (until then every road is drawn solid) · from: built without the editor, 2026-12-06
- [ ] See the fog on each level: far hills fade into the sky, no hard edge on high ground; check Performant's frame rate in the open · from: built without the editor, 2026-12-06
- [x] The phone can't be read unless looked at closely: held nearer when taken out (about 1.8× bigger), screen drawn 4 px a dot and mip-mapped so it doesn't shimmer · from: you said
- [x] The map showed no way: now always drawn from the arrow, thick on roads, dashed across country to the flag, redrawn as you go · from: you said
- [ ] See both in play: the screen readable without looking down, the way from the depot to the mast drawn; check the held phone doesn't hide too much of the road while driving · from: built without the editor, 2026-12-06
- [x] Looking down zoomed in on the phone too much: the zoom eased to 0.85 (was 0.52) · from: you said
- [x] The map drew one straight line, not the way by road: the broken span was mismeasured in builds (static batching), cutting every nearby road out; now measured from its colliders · from: you said
- [x] Day 1, mast: with the bridge out no road on the depot side reached the mast; the map led to the river bank and pointed across the water · from: you said · done: a ford south of the long bridge (design/quick-specs/demo-ford-2026-12-06.md), patched into the map as it stands; the way by road is now 3.7 km
- [ ] Drive the ford in the BANZ: the map leads over it, it doesn't stall or stick, the water stays below the hubs; screenshot to evidence · from: built without the editor, 2026-12-06
- [ ] Repack and upload the demo map zip (tools/assets/pack_demo.pl) so a fresh checkout or CI gets the ford · from: built without the editor, 2026-12-06

## 2026-12-07: mud on the body (design/quick-specs/mud-skin-2026-12-07.md; built, not yet played)

- [x] Mud splatter looked spiky, showed as lines from the side, and got inside the cab: flat pats were stuck where no wheel could throw (inside faces, under the bonnet, the cab floor, door furniture, mirrors, wipers, seals) and cut through the thin panels. Now mud goes only where a tyre can throw it (a clear line from the tread) or where the face is open to the outside (wading), and it is drawn as a skin on each part that follows the panel and wraps its edges · from: you said · checked in Blender on the BANZ, evidence mud-*-2026-12-07.png
- [ ] See it in play: drive the BANZ through a bog and through spray, look at the fender lips, the bonnet edge and the cab; check the frame rate on the low setting · from: built without the editor, 2026-12-07

## 2026-12-07: the UI overhaul (design/quick-specs/ui-overhaul-2026-12-07.md; built, screenshotted, not yet played)

- [x] Restyle every screen to the UI system (fonts, colours, zones, key caps): HUD, job panel, compass and objective line, vitals, menus, settings, pause, loading, intro, day card, ending, notes · from: you said · evidence ui-*-2026-12-07.png
- [x] Add the missing HUD parts: toasts, speaker subtitles, the save indicator, the passed-out cards (wait it out / wake in the hut) · from: you said · evidence ui-hud-news, ui-passed-out
- [x] The loads card wrapped its detail line; compass winds were cut at the ends of the strip; the HUD showed through the pause menu; the day title ran past the card's edge · from: screenshot run of 2026-12-07
- [ ] Play it with the keyboard, then a gamepad: every menu, the settings tabs (Q/E, LB/RB), the passed-out cards; the hints switch to pad buttons · from: built without the editor, 2026-12-07
- [ ] Choose *Wake in the hut* once: 6 hours later, in the hut, fed and warm, 120 paid; and *Wait it out* still works as before · from: built without the editor, 2026-12-07
- [ ] Try a 4:3 and a 21:9 window: in 4:3 the job panel should drop under the objective line and the toasts under it; nothing overlaps · from: built without the editor, 2026-12-07
- [ ] Text size 150 % and high contrast: rows and panels still fit, nothing clips · from: built without the editor, 2026-12-07
- [ ] Small diamond marks show over the BANZ cab controls while driving (ui-hud-drive): check they are the control marks meant to be there, not stray · from: screenshot run of 2026-12-07
- [ ] The day title breaks onto a second line with one word ("OFF") at 64 px: split it into title and subtitle, or shorten it · from: screenshot run of 2026-12-07

## 2026-12-07: mud bears a tyre (design/quick-specs/mud-bearing-2026-12-07.md; built, driven by the bench, not yet played)

- [x] The BANZ, and every truck, sank and got stuck in mud: the mud bore nothing, so the tyres went to the dug bed under it (up to about 0.75 m) and the axles ploughed. Now the mud bears a rolling tyre (about 0.12 m for the BANZ, 0.2 m for the HAULER), a spinning one digs in, and the belly holds a truck back by at most 0.15 of its weight · from: you said · evidence mud-bearing-*-2026-12-07.png and mud-bearing-bench-2026-12-07.txt: all three through fresh mud gently and flat out (BANZ 9 km/h, GROG and HAULER 6.5 km/h, first gear low range)
- [ ] Play it: the BANZ, the GROG and the HAULER through the bogs on the way to the mast, keyboard (full throttle) and in rain; does it still feel hard going, or now too easy? (`Sink`, `Cling`, `BellyMax` on the field) · from: built without the editor, 2026-12-07
- [ ] Get properly stuck once (spin in place in a deep bog): it should dig down, then back out along its own ruts or need the winch; the bench never got stuck to try this · from: mud bench of 2026-12-07
- [x] A pale strip showed along the edge of some mud fields (the water under the mud catching the sky) · from: mud bench screenshot of 2026-12-07 · done: the water is now matte-under-gloss slurry (rut-water-look-2026-12-07.md)

## 2026-12-07: water in the ruts (design/quick-specs/rut-water-look-2026-12-07.md; built, screenshotted)

- [x] The ruts left a smooth black strip: the water under the mud was a flat near-black mirror (no texture, smoothness 0.93). Now it is slurry: the bog mud's own photo and relief, darker, under a glossy clear coat; and rut bottoms keep torn clods (`TreadClods` 0.5, was 0.3) that stand through it · from: you said · evidence rut-water-before/after-banz-2026-12-07.png · you: "looks good"
- [ ] HaulerGlassMaterials.ValidateHdrp falls back to glass (transparent) keywords in batch runs because HDRP's validator isn't found there; MudLook sets its own keywords, but other materials made in batch may come out wrong · from: building the slurry, 2026-12-07

## 2026-12-07: spoken voice lines (design/quick-specs/voice-lines-2026-12-07.md; game side built, clips not yet made; hand-over in tools/voice/HANDOVER.md)

- [x] Every spoken line has a key, and plays its clip with its subtitle when there is one (Marta and 0000 through the phone's band, the driver on a voice of their own); a line with no clip shows its subtitle as before · from: you said · compiles, 0 errors; not yet played with clips
- [x] Two driver voices, a man's and a woman's, chosen in Settings > Audio > YOUR VOICE · from: you said · built, not yet played
- [x] Marta's "what's next" says the next job in words (three lines by the note), and the last stake says "That was the last one" · from: you approved the line list
- [ ] Voice takes: Marta and the driver (man) have two each in tools/voice/takes/, not yet picked; the driver (woman) and 0000 still to design · from: stopped to move PCs, 2026-12-07
- [ ] Generate the 99 lines with Qwen3-TTS (1.7B Base, cloned from the chosen takes), finish them and copy into Assets/_Project/Audio/Voice/; build the table (VoiceLinesBuilder.Build) · from: stopped to move PCs, 2026-12-07
- [ ] Build the demo and play it: the log shows `[voice] … clip` for Marta's first call and the flask; screenshot to evidence · from: voice lines, 2026-12-07
- [ ] A voice volume slider apart from the master volume (VoiceLines.DriverVolume and PhoneVolume are only in the asset for now) · from: voice lines, 2026-12-07
- [ ] CiBuild.Demo doesn't rebuild the voice table: run VoiceLinesBuilder.Build after adding clips, or have the demo build call it · from: voice lines, 2026-12-07
