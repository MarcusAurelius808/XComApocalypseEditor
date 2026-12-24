# Changelog

## v14

Cleanup release following an external code review. Fixes:

- **Vehicle table fingerprint is edit-resilient.** It previously required the
  exact stock constitution values (Valkyrie 450, Annihilator 700, Mothership
  2800), so editing any of those hulls made the table unfindable on the next
  load and emptied the Vehicle Types tab. The check is now structural.
- **Placeholder rows can no longer write.** When a table was not found, the
  Vehicle Types and Unit Types tabs showed a placeholder row whose field
  boxes were still live; editing one wrote near offset 0 of the EXE. Both
  tabs now guard against it, and the vehicle field boxes disable outright.
- **Advanced Quantum Physics Lab and Advanced Workshop are 2x2** (they were
  treated as 1x1; only the Vehicle Repair Bay and Advanced Biochemistry Lab
  were listed). Facility removal is also marker-driven now, so companion
  cells are never orphaned even for a facility outside the 2x2 list.
- **Inventory tab follows the Agents tab.** Picking an agent on the Agents
  tab left the Inventory tab showing the previous agent; the tabs now stay
  in sync both ways.
- **127-round cap completed, without silent clamps.** Inventory ammo edits
  are now capped at 127 like the equipment tab. In the equipment tab, an
  existing rounds/charges value above 127 is displayed as-is and preserved;
  previously any edit silently clamped it to 127. Only new edits are capped.
- **Unsaved-changes warnings.** Closing the editor or opening another file
  with unsaved edits now prompts first. Saving also warns when a file
  changed on disk since it was loaded (e.g. the game saved meanwhile).
- **Stale TACP.EXE pairing fixed.** Opening a UFO2P.EXE with no TACP.EXE
  beside it previously kept the previous game's TACP.EXE loaded, so synced
  edits could land in the wrong copy. It is now unloaded, with a note in
  the status line.
- **Personal details scrubbed** from comments, help text, research notes
  and test messages. `.gitignore` now covers the real save filenames
  (`SAVEGAME.*`, `TACTGAME.*`, `STRTGAME.*`).
- Test harness: documents its reference-save calibration, exits cleanly
  when `APOC_SRC` is unset, and gains regression checks for the fixes above.

## v13

- Clip "Charges / rounds" and weapon per-slot "Rounds" boxes capped at 127
  (clip rounds are a signed byte in-game; higher values wrap negative and
  the clip becomes unusable).

## v12

- Agent Inventory tab added; Agents tab armor-mirror offset fixed.
