# ApocEditor v2 — research notes

Status of this file: research notes from the v2 development round. Much of
it has since been built; it is kept as a record of how the formats were
pinned down. All offsets below were checked against real game files
(SAVEGAME.00 1,972,750 bytes, UFO2P.EXE 1,705,790 bytes, GOG build).

## 1. Agents — loadouts + weapon stats

### 1a. Weapon-stat editing (EXE) — feasible, but needs the stats table located
- Equipment name strings live in UFO2P.EXE starting ~0x14A000 (decimal 1,353,072):
  "Empty", "Megapol AP Grenade", "Megapol Stun Grenade", "Megapol Smoke Grenade",
  "Marsec Proximity Mine", "Marsec High Explosive", "Megapol Lawpistol" (1,353,184),
  "Megapol Lawpistol Clip", "Marsec M4000 Machine Gun", "Marsec M4000 Gun Clip",
  "Megapol Laser Sniper Gun" (1,353,272), "Megapol Laser Pod" (1,353,297),
  "Megapol Auto Cannon" + AP/HE/IN clips, "Megapol Plasma Gun/Pod",
  "Marsec Heavy Launcher" + missiles, "Marsec MiniLauncher" + missiles,
  "Megapol Stun Grapple", "Alien Gas Grenade", "Tracker Gun/Clip", "Multi-Tracker",
  "Psi-Grenade", "ForceWeb", "Toxigun" + A/B/C clips, "Dimension Destabiliser",
  "Mind Shield", "Mind Bender", "Alien Detector", "Disruptor Gun",
  "Devastator Cannon", "Boomeroid", "Power Sword", "Brainsucker Launcher",
  "Entropy Launcher", "Dimension Missile Launcher/Missile", "Vortex Mine",
  "Personal Disruptor Shield", "Personal Teleporter", "Personal Cloaking Field",
  "Dimension Force Field", "Energy Pod", "Medi-kit", "Motion scanner",
  "Brainsucker Pod", "Entropy Pod", "Incendiary Grenade", then the armor pieces
  ("Megapol Leg Armor" 1,354,148, etc.).
- **Name correction — important before building:** there is NO "Marsec Laser Sniper Rifle"
  and NO "MegaPol Pistol" in the EXE. The closest exact names are
  "Megapol Laser Sniper Gun" + "Megapol Laser Pod" (ammo), and "Megapol Lawpistol".
  His "already modified" weapons need matching to these exact EXE names first —
  ask/show him the EXE name list in the editor rather than trusting the paraphrase.
- The stats table for these items (damage, accuracy, range, fire rate, weight, ammo type)
  is NOT yet located. Apoc'd edits weapon stats, so a table exists; it is most likely
  a fixed-stride record array indexed in the same order as the name strings above.
  Next step at build time: find it via OpenApoc's equipment-type parsing
  (OpenApoc reads the original EXE data; its `AEquipmentType` / equipment rules are
  the reference) or by diffing a file Apoc'd has edited for a known weapon.
  Do NOT guess stride/offsets — an unverified weapon-table edit can corrupt the EXE.

### 1b. Agent loadouts (savegame) — NOT yet decoded; do not build on a guess
- Agent record: 206 bytes at save offset 134506 + i*206. Known: name +0 (22),
  stats current +46..+55, base +58..+70, armor +78..+82, deployed-unit slot +84 (u16).
- The tail (+86..+205) contains per-agent data that varies by agent and is NOT yet
  mapped to equipment. Examples (verified in a reference save):
  - Agent 0, +86..: `04 02 00 00 09 00 15 00 1c 00 1b 00 22 00 2b 00 12 00 1a 00 1a 00 …`
  - Agent 5, +86..: `09 00 07 02 00 00 09 00 19 00 1e 00 0b 00 30 00 49 00 …`
  - Agent 6, +86..: `0c 00 09 02 00 00 19 00 1e 00 48 00 13 00 56 00 …`
  - Tail +150..: agent 0 has `a6 00 20 00 00 00 a6 00 20 00` twice; agent 5 has
    `e0 03 a0 01 00 00 e0 03 a0 01`; agent 6 has `40 07 a0 00 08 00 40 07 a0 00`.
  - Agents 2–5 share an identical tail, which suggests a shared template/loadout,
    but that is a hypothesis, not a decode.
- In Apocalypse, an agent's carried gear is normally assigned from base stores on the
  Equip Agent screen and travels with the agent into the battlescape unit record
  (158-byte units at save offset 176240 + slot*158; armor mirror already mapped at
  +36..+40). The loadout may live in the agent tail, in the unit record, or in the
  base-stores section — none of these is proven yet.
- Build plan: (i) locate the weapon-stats table first (1a); (ii) decode the agent
  tail by comparing two saves that differ ONLY in one agent's loadout, or by
  reading OpenApoc's save loader; (iii) only then add "assign loadout / copy loadout
  to other soldiers" with a per-agent equipment grid. A "copy loadout" that writes
  to the wrong tail bytes would silently corrupt agents.

## 2. Ships — Your Vehicles (savegame): loadouts + per-craft stats

- Vehicle record: 630 bytes at save offset 33136 + i*630. Known: +0 flag, +2 type (u16),
  +4 name (22), +298 owner (u16, 0 = X-COM).
- **Candidate per-craft fields — plausible, NOT verified:**
  - +300 (u16): matches the EXE type Constitution for most craft in the
    reference save (Valkyrie 450, Hawk 460, Annihilator 700, Stormdog 45).
    Two exceptions prove it is a live value, not a copy of the type table:
    one hovercar reads 49 against a type Constitution of 70 (damaged?), and
    one Retaliator reads 550 against a type Constitution of 450 (shield/
    module bonus? or a different field).
    Treat +300 as "current hull, candidate" until a damaged/repaired pair confirms it.
  - +376..+392 (u16s): read 100 across most craft, varying on others —
    candidate per-facing armour/shield values; unconfirmed.
  - +124..+186: repeating 8-byte groups (e.g. Valkyrie: 22, 36, 11, 5, then
    39, 35, 11, 5, …) — candidate passenger/equipment slots; unconfirmed.
  - +240, +246..+256, +372..+404: values that track the craft's state (damage,
    position, fuel?) — unconfirmed.
- What IS safe to build now: per-type stats already live in the EXE tab
  (Constitution, armour facings, weight, passenger capacity — VehicleFields in
  GameData.cs). Per-craft editing must wait for the +300/+376/+124 candidates to
  be confirmed by a before/after pair (same craft damaged then repaired, or
  weapon fitted then removed). Do not expose weight/armor/shields/weapons
  per-craft until that check passes — the wrong offset here writes into
  position/fuel data.

## 3. Base Layouts — legend + live current-base editor

### 3a. Legend — trivial, build it first
- The meaning is already in the code (MainForm.cs, BuildLayoutsTab) but only in a
  textbox BELOW the grid, which is why he missed it:
  green (MediumSeaGreen) = buildable, dark grey = blocked,
  gold "L" = Access Lift cell (fixed, cannot be toggled).
- Fix: put a visible legend ABOVE the grid with coloured swatches + labels, e.g.
  "■ Green = buildable   ■ Dark = blocked (no planning permission)   ■ Gold L = Access Lift (fixed — every base needs one, cannot move or remove it)",
  plus one line under the picker naming which building uses the selected layout
  (verified against a reference save).
  Also label what a change means: toggling a cell changes the footprint for EVERY
  building sharing that layout, not just one base; "Open ALL" opens all 16.
- No format research needed for 3a.

### 3b. Live current-base editor from the savegame — promising lead, NOT yet located
- Base/building name strings ARE in the save (in the reference save at file
  offsets 122732 and 123434, 702 bytes apart). The u16 immediately before
  each name is a building index (39 and 84 in that save).
- The facility placement for each base (which cell holds Living Quarters, Lab,
  Workshop, Hangar, etc.) has NOT been located. An earlier exhaustive search found
  no copy of the 64-cell layout grid/bitmask in the save in any encoding, so the
  live editor cannot be built by editing the layout table — it needs the
  base-facility array, most likely in the records around offset 122732 / 123434
  or in a separate base section nearby.
- Build plan: dump the ~702-byte records at 122732 and 123434 field-by-field,
  compare the two bases cell-by-cell against the facilities visible in-game
  (22 and 32 facility cells in the reference save), and only then add a
  per-base grid that shows the actual facility in each cell (with names, not just
  open/blocked) and lets the user move/add facilities. Until the facility encoding is
  proven, ship 3a only.

## Build / verify discipline (already established in this project)
- Source: `~/workspace/apoc-editor/src/` (GameData.cs, MainForm.cs);
  harness: `test/Harness.cs`. Run the harness against copies of real game
  files after every change and
  extend it with checks for each new table before exposing it in the GUI.
- Tables are found by signature checks, never blind offsets; nothing is written
  until Save, and every save drops a timestamped backup in ApocEditorBackups.
- Accuracy handling stays as v1 (Max = 100 in both stat blocks, save scale).
- GUI itself is still untested on Windows (no Windows here) — first launch remains
  the real GUI test, same caveat as v1.

## Open questions (only if needed at build time)
1. Which exact weapons were already modified in a given EXE? The EXE name
   list ("Megapol Laser Sniper Gun", "Megapol Laser Pod", "Megapol Lawpistol", …)
   is the reference.
2. For the live base editor: a screenshot / list of which facility sits in
   which cell would pin the facility encoding in one comparison.
3. For vehicle per-craft stats: a craft damaged and repaired (or a weapon
   fitted/removed) between two saves would confirm +300 / +376 / +124.
