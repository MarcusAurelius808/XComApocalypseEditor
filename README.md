# ApocEditor

A Windows editor / trainer for **X-COM: Apocalypse** (1997), in the spirit of the
classic Apoc'd tool. It edits both the game's data tables inside `UFO2P.EXE`
(and the tactical EXE where applicable) and your savegames.

Current version: **v14**

## What it edits

**Savegame tabs**

- **Agents** — stats (both stat blocks), assignment, armor, heal-all, and a
  one-click "Max" profile: TU/Health/Reactions/Strength/Bravery/Psi 100,
  Stamina 200, Accuracy 100 (Current) / 4 (Base).
- **Agent Inventory** — what each agent is carrying, including clip
  charges/rounds and weapon rounds. Rounds edits are capped at 127 — the
  game reads clip rounds as a signed byte, so anything higher wraps
  negative in-game and the clip becomes unusable. An existing higher value
  is shown as-is and left untouched until you edit it.
- **Ships – Your Vehicles** — your actual fleet in the save.
- **Your Bases** — your bases in the save.

**EXE tabs** (data tables located by structural fingerprint, not fixed offsets,
so they survive different EXE builds)

- **Ships – Vehicle Types** — the 33 vehicle type records.
- **Unit Types** — the 47 agent/unit type records and their base stats.
- **Base Layouts** — the 16 base layout templates (64 bytes each).
- **Weapons & Equipment** — weapon and equipment definitions.
- **Vehicle Equipment** — vehicle weapon/equipment definitions.

## Safety

- Nothing is written to disk until you press **Save all changes**.
- Every save first creates a **timestamped backup** of the file being changed.
- Closing the editor or opening another file with unsaved edits prompts
  first, and saving warns if a file changed on disk since it was loaded
  (for example, the game saved while the editor was open).
- Open a whole game folder, or point it at the individual files
  (`UFO2P.EXE`, savegame) yourself.

## Known issues

- Base-layout edits: edited layouts open correctly in the EXE, but in-game
  base building has still reported "planning permission denied" in testing —
  possibly the running game not using the edited EXE. Unresolved.
- Research state and base-store quantities are not yet cracked, so the editor
  deliberately does not guess at them.

## Building

Requires the .NET 8 SDK. From the repo root:

```powershell
# Self-contained single-file EXE (no .NET install needed on the target PC)
dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

# Or a small framework-dependent build (requires the .NET 8 desktop runtime)
dotnet publish src -c Release
```

The test harness in `test/` exercises the data-layer parsing
(`GameData.cs`) against copies of real game files:

```powershell
$env:APOC_SRC = "C:\path\to\folder\with\UFO2P.EXE+TACP.EXE+SAVEGAME.00"
dotnet run --project test
```

Many checks pin exact values from the author's reference save, so against
a different save those specific checks will fail even though the editor is
fine — see the header comment in `test/Harness.cs`.

## Disclaimer

Fan-made tool. Not affiliated with or endorsed by 2K, Take-Two Interactive,
or MicroProse. X-COM is a trademark of its respective owners. This repository
contains **no game files** — you need your own legally obtained copy of
X-COM: Apocalypse to use the editor. Use at your own risk; keep backups
(the editor makes them for you, but still).

## License

MIT — see [LICENSE](LICENSE).
