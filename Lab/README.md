# Civ2-clone Lab

Use .NET 9 and Python 3. Run from the repository root. The lab uses the core and its Lua opponents without opening Raylib.

```sh
dotnet test Core.Tests -c Release
dotnet build Lab -c Release
python3 Lab/check.py
lab=Lab/bin/Release/net9.0/Lab.dll
data=Core.Tests/TestFiles
dotnet "$lab" "$data/test_classic.sav" "$data" /tmp/seat-a 1 7 100 90
dotnet "$lab" "$data/test_classic.sav" "$data" /tmp/seat-b 1 7 100 90 /tmp/seat-a/record.jsonl
```

Arguments in order are the classic save, resource directory, fresh output directory, local civilization number, seed, round transitions, timeout in seconds and optionally a trusted Lua file or a prior JSONL recording. Existing recordings are protected. The engine can print verbose diagnostics on stdout. Read result.json only on exit 0. A timeout exits 124. Use separate processes and output directories for parallel runs. Inputs may execute Lua with host privileges. Only use trusted inputs.

The initial position is the loaded active civilization. A round transition occurs when the engine increments its turn counter. The last sample precedes the next round's scheduled city work. The timer includes policy, recording and simulation, excluding startup. The supplied version 44 MGE fixture lacks city names, so the lab supplies generated names when the table is empty.

## Observation and verification limits

The default policy receives scalar values for turn, active unit, position, adjacent visible city coordinates and owners, and whether founding appears possible. It may return "found" or "skip". The engine rechecks adjacency, unit and terrain before founding. The policy receives no game object, no NearestEnemy helper and no enemy unit feed. Research takes the first offered choice and production continues. This is a narrow experiment. Lua is trusted and the experiment does not certify human-equivalent play across all orders. Other civilizations use the existing unrestricted AI.

Replay consumes recorded local unit orders without running the seat policy. It repeats deterministic defaults and the opponent AI. Each round verifies a digest over selected city, unit and civilization fields. Hidden state is excluded from policy inputs. Raw logs and evaluator fingerprints stay private. These checks do not prove complete state equality or original game fidelity. No outcome earns a victory label.

At the tested build, 174 tests passed. Three fresh runs of seed 7 (two concurrent) took 3.68–3.94 seconds for 100 transitions, with 7,977 scheduler steps, eight cities and 120 units. All three recordings and a replay were byte-identical. Changing the first order failed at record 5. Re-run Lab/check.py on each revision.

## Native ToT assessment (#5)

Use a private local installation. The diagnostic run with zero rounds and seat zero infers the saved player and writes probe.json. For example, with the appropriate base rules directory:

```sh
dotnet "$lab" "$CIVTOT_HOME/FallRome/ROMFALL.scn" "$CIVTOT_HOME/Original" /tmp/rome 0 7 0 60
```

The save directory takes priority over base resources. Scenario selection dialogs are bypassed. For live experiments start from a prepared save for the desired side. Compare the probe with a separate original run and record a matching input hash before comparing measurements.

| Case | Source evidence and first check | Runtime status |
|---|---|---|
| Bundled MGE | 75×120 stored grid, one map, nine units, no cities, turn 1 | Tested through turn 101 |
| Original ToT | Check starting player, turn and unit ownership against the original | Private input unavailable |
| Fall of Rome | Classic reader parses objective weights and thresholds. Compare an actual city transfer, event and deadline for both sides | Unverified |
| Midgard and science fiction | Reader loads map indices and transporter records. Check the destination map, passengers and an AI crossing | Unverified |
| ToTPP scenario | Compare callbacks and extended map records. NeoLua hooks alone do not establish ToTPP behavior | Unverified |

The reader in Engine/src/OriginalSaves/Read.ClassicSav.cs handles map offsets near lines 468–510 and objective fields near 1193–1221. Game.LoadGame.cs retains the scenario. Inspection found no general turn-loop consumer of the imported victory thresholds. Raw city totals in probe.json exclude wonders and are diagnostic only. Never infer a winner from them or from a successful load. Keep the clone as a GPL comparison project. Budget 3–5 developer days for private fixture comparisons, then roughly 10–25 days for a bounded event and scoring pilot if the import matches. Multi-map movement and ToTPP require separate estimates after a native trace.

After successful simulation or verification, player.json contains only the seed, seat, local unit observations and orders. Each entry gives the turn, unit ID, position, map, visible adjacent cities, founding hint and chosen order. It excludes evaluator totals, state digests, host paths and source files. The check compares exports across all four successful processes. result.json separates the simulation or replay time (including transcript writes) from the time to extract and write the player view. A round limit is an unfinished game.

With six concurrent game jobs and rebuilds on this shared host, the export-enabled build took 13.36–16.15 seconds for each of the same three trials. Replay took 9.50 seconds. Export added 0.026–0.074 seconds. The logs and player exports still matched. Use isolated measurements for capacity planning.

### Private fixture results

Original, Fantasy and Midgard initially failed on deleted unit slots. A slot with a negative stored X coordinate can still contain a stale map index. The reader now skips those slots before looking up map or unit type data. The live unit IDs retain their original slot numbers. A live unit referring to a missing map produces an explicit error.

| ToT input | Runtime result after the fix |
|---|---|
| Original `Ph_Auto2.SAV` | Seat 4, turn 43, one map, 37 live units, 10 cities. Three 100-transition runs took 6.50–9.35 s of simulation and recording. All four logs, including a 2.50 s replay, have the same digest. |
| Fantasy `Ya_Auto.SAV` | Seat 4, turn 1, four 40×50 maps, six live units, two cities. Load probe only. |
| `Midgard.SCN` | Seat 1, turn 1, four 61×163 maps, 70 live units, eight cities. The ToTEngine boot summary reports 75 slots and four cities on the same input. Position parity is open. |
| `ROMFALL.scn` | Scenario rules fail at `RulesParser.ProcessExtraMovementAdjustments` on a binary token in the supplied override. The separate `ORACLE1.SAV` snapshot using Original's rules opens with 146 cities and 711 units. |
| Warring States | The rules parser rejects terrain code `Ccc` before the scenario loads. Lua callback, transporter and victory behavior remain unverified. |

The Original run used the same `Ph_Auto2.SAV` as ToTEngine inspection, SHA-256 `5a09001f4068503704ec7353092ea5cf1fbfa501240ace4b5779f98d47087eef`. All trials stopped at the chosen cap. The replay digest is `2a758095f5b7566889a984eae52749b9d85312b6459f0ed5810d849e05313609`. Timings include recorded views and the existing Lua opponents. No interactive original-executable match or native victory was established.

With the MGE installation as the resource directory, the version-44 shared test fixture completed three 100-transition runs with 93,888 bytes per transcript. Wall time was 5.75–11.25 s and child CPU time was 4.66–5.19 s. Simulation and recording took 4.19–8.28 s. The separate replay took 8.90 s wall time under concurrent load. The OpenCiv2 runs share the save, seat, seed and resource installation. They use a different seat policy, opponent implementation and recording scope. [Comparison](https://github.com/diegoami/totengine/blob/main/docs/experiment-comparison.md)
