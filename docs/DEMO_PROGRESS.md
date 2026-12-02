# Demo release plan — progress

Where the work on [DEMO_RELEASE_PLAN.md](DEMO_RELEASE_PLAN.md) stands. Everything marked *written* compiles
outside Unity (`perl tools/checkbuild/offunity.pl`) and has **not been run in the game** unless it says so.
Items marked *needs you* cannot be done from code alone.

## Week 1 — a releasable build
- Written: demo build (`Breaker ▸ Build ▸ Demo (Windows)`, `CiBuild.Demo`), `BREAKER_DEMO` / `BREAKER_DEV`
  (`BreakerBuild`), player log file (`BreakerLog`), version in the menu corner, first-launch graphics level,
  Recover vehicle in the pause menu (`VehicleRecovery`), itch.io job in CI, guard against rebuilding a map by accident.
- Done: the built demo scenes and prefabs are a release zip (`tools/assets/pack_demo.pl`, `fetch_demo.pl`), not in Git.
- Needs you: `BUTLER_API_KEY` and the Unity licence secrets in the repository settings; the IL2CPP module in Unity Hub;
  FMOD project registration and its logo for the credits.
- Not done: credits screen.

## Week 2 — no developer controls, rebinding
- Written: every key is a `Controls` action, rebindable in Settings ▸ Controls and shown on screen as set; clock
  keys, F5/F6/F1/TAB only in developer builds; debug tools left out of demo builds; `ReleaseRulesTests` (passing).
- Written: terrain layers blend by height (needs the map rebuilt, then `pack_demo.pl` again).
- Different from the plan: controls are Input System actions made in code, not the `InputSystem_Actions` asset.
  Gamepad buttons are fixed; only keys can be rebound, and there are no gamepad glyphs yet.

## Week 3 — playing together from the main menu
- Written: NEW GAME / PLAY TOGETHER (HOST with crew size, JOIN by address) in the main menu; no lobby, the session
  starts with the map (`SessionPlan`); crew state on the session (`ExpectedCrew`, `Present`, `CrewState`), sent to
  the guest; "WAITING FOR THE CREW 1/2" with the join address under the compass; nobody can drive off while
  waiting (parking brake held, no gear), with the driver's line as a subtitle; Pause ▸ Start without the others.
- Limits: the link still carries **two players** (host + one guest). Join codes, invites and relay need the
  network backend of week 4 (your Epic Developer Portal setup). Never tested over a real connection.

## Week 4 — the hut, the keys, whose vehicle is whose
- Written: a walk-in truckers' hut at the depot, built by the map builder to the brief in
  `design/levels/truckers-hut.md` (weatherboard and tin outside; inside a pot-belly stove, a table for four under
  a lamp, shelves, the district map, coats and boots, the key board by the door); everyone spawns by its table. Keys on the board (`KeyBoard`, `CrewKeys`): the ring you take is your
  vehicle and your role; only its key holder can drive it, anyone can ride. Taking keys or pressing the fob key
  flashes the vehicle's hazards and main beam three times and shows `YOUR TRUCK · NAME` over it for 20 s.
  A general look-and-press-E interaction for things in the world (`WorldUse`).
- Needs you: rebuild the demo map (`Breaker ▸ Maps ▸ Demo 3 km`) so the hut exists, then `perl tools/assets/pack_demo.pl`.
- The day starts seated at the table with a mug in the hand, sipping now and then; a walk key stands up. Tea, stew
  and the flask are drunk from a mug raised to the mouth (`HutStart`, `HeldCup`; `design/ux/morning-at-the-table.md`).
- Not done: refilling tea, clinking mugs, the stove and radio sounds, arriving through the door,
  frost and breath, the cold start, keys shown to the other player, the navigator role for a fourth player.
- **Blocked on you:** the Epic Online Services transport (join codes, relay). It needs your Epic Developer Portal
  account and product ids, and the EOS SDK, whose licence you have to accept. Until then joining is by address.

## Week 5 — the phone and day 1 of the story
- Written: the driver's phone (`Phone`): it rings, the phone key answers, calls are spoken as subtitles, texts beep
  and wait for coverage, and taken out it shows the time, the signal, the last text and the day's notes ticked off.
  Coverage from the radio mast by distance and line of sight (`Coverage`). All lines in one table (`DialogueLines`).
- Written: day 1, "The village is cut off" (`StoryDirector`): Marta's call in the hut, then (1) reach the mast,
  (2) bridge section from the sawmill to the washout, which puts the missing span back, (3) fuel drums and the
  clinic box from the depot to the village; each stage with its call, text, note and a line under the compass;
  progress saved per map. The longest bridge is built with its middle span out (`StoryBridge`), with BRIDGE OUT
  boards, and the washout is a place loads can be taken to. The scout car can plant twelve route stakes.
- Needs you: rebuild the demo map and pack it again (the hut, the broken bridge and the washout are builder work).
- The phone is a handset in the hand (`PhoneHandset`): a dot screen drawn from what the phone knows, held up to be
  read, glanced at when it rings or a text comes, at the ear on a call; the right arm reaches for it. Nothing of it
  is on the interface. It has a home page (messages, today, call Marta, torch), worked with the wheel and the mouse
  buttons or Page Up/Down, Enter and Delete. Brief and what has been checked: `design/ux/phone-and-vitals.md`.
- Different from the plan: there is no voice yet (subtitles only, a ringtone and a text beep); answering late does not join mid-call.
- Not done: voicemail, the reply softkeys, help texts when stuck or at dusk, calls between players, quick texts,
  stakes on the compass and sent to the other player, the story on the guest's machine, the results card, days 2–3.

## Week 6 — talking, results, money
- Written and tested: one signal model for mast coverage and walkie range (`SignalModel`), and the radio filter
  (`RadioDsp`: 300–3400 Hz, coarsened, dropping out and hissing as the signal fails), with unit tests that run in CI.
- Written: voice between the two players (`VoiceChat`): spoken voice within about 18 m heard from where the other
  player stands, and a walkie-talkie on a held key that reaches about 2.6 km in the open and breaks up behind hills.
- Written: the day's results card (time, recoveries, earnings, one to three stars); diesel is charged per litre
  when the pump stops; recoveries are counted.
- Never run: voice has not been tried with a microphone or over a link. It needs the two-PC test of week 8.
- Not done: phone calls between players, walkie channels and the cab set, half-duplex, per-player colours,
  solo vehicle switching beyond walking between vehicles.

## Week 7 — the body: hunger, thirst and warmth
- Written and tested: `BodyNeeds` (pure, with unit tests): thirst, hunger and warmth run down with time, effort,
  cold and rain, and come back with drink, food, a heated cab or the stove; low needs slow the walk and shake the
  hands; four difficulty levels (Settings ▸ Hunger, thirst, cold).
- Written: `PlayerNeeds` on the player: tea at the hut table, stew on the stove, a six-cup flask and sandwiches to
  carry (keys 8 and 9), the driver muttering when something runs low, and the vitals panel (heart rate, body
  temperature, food and water) top right, shown when something is low or the pointer key is held. Saved per map.
- Written: Marta's help texts when a truck sits spinning in mud for twenty seconds, and at dusk.
- Not done: fainting at empty (week 10), trembling hands on the wheel, shivering, the cold start and frosted
  glass, the village shop and food that costs money, cab storage, sharing between players, first-time tips.

## Week 8 — the network test week
- **Blocked on you.** It needs two PCs, and the plan wants it over Epic Online Services, which needs your portal
  setup. Nothing in the two-player code (session, seats, crew state, voice) has ever run over a real link.

## Week 9 — strange things
- Written and tested: `AnomalyPacer` (pure, unit-tested): whispers every six to ten minutes and events every twenty
  to thirty, nothing in the first twenty minutes, four minutes between any two, only when the moment suits, seeded.
- Written: `AnomalyDirector` with eight whispers (lamps flicker, wipers start, the compass swings, the clock jumps
  twelve minutes, a text from 0000, the cab light, birds and wind cutting out, the hazards) and four events
  (something lands on the cab roof and the suspension takes it, a call from 0000, a light among the trees, someone
  at the edge of the forest who is gone when looked at). Nothing repeats in a session. Settings ▸ Strange things.
  In a developer build F9 and F10 play the next whisper and event.
- Not done: the three night set pieces, anything that needs sound (voices in static, the breathing), handprints
  in frost, footprints in mud, per-player events sent by the host, flicker reduction.

## Week 10 — fainting and death
- Written and tested: `Condition` (pure, unit-tested): fine, unconscious (light, serious, critical) or dead; a body
  left in the cold worsens to death in about thirteen minutes, sooner wet or at night; in the warm a light case
  wakes in four to six minutes; water gives a minute; treatment helps a step at a time; nobody dies on Forgiving.
- Written: `PlayerCondition`: a need left at empty for one to four minutes, a hard blow from a vehicle, or water over
  the head puts the player out. A hard cut to black with `YOU'RE NOT CONSCIOUS`, the world muffled, the body lying
  where it fell. Alone, the hours pass: `YOU COME TO. 14:20`, weak and cold, or `YOU DID NOT WAKE UP.` and the next
  morning in the hut as the replacement driver, with the bill. Deaths show on the day's card. Settings ▸ Consequences.
- Not done: everything that needs the other player — finding the body, checking it, warming, bandaging, carrying,
  dragging, loading, the clinic and its doctor, the funeral, the photo on the hut wall. Falls from a height do not
  count yet. In a two-player session each player's faint resolves as if they were alone.

## What has to happen before more is worth writing
1. **Rebuild the demo map** (`Breaker ▸ Maps ▸ Demo 3 km`): the hut, the key board, the tea and stew, the broken
   bridge and the washout only exist after a rebuild. Then `perl tools/assets/pack_demo.pl`.
2. **Play day 1 once**, start to finish. Weeks 2 to 10 were written without the game being run; the pure parts are
   unit-tested (27 tests), the rest only compiles.
3. **Two PCs** for the network test week, and your Epic Developer Portal setup if the plan's backend is to be used.
4. Art and sound the plan lists (vehicle textures, props, recorded and generated voices) are not code.
