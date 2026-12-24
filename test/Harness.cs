// ApocEditor regression harness.
//
// It runs against COPIES of real game files (never the originals): set
// APOC_SRC to a folder holding UFO2P.EXE, TACP.EXE and SAVEGAME.00.
// APOC_SRC2 / APOC_SRC3 optionally point at a second save / EXE pair
// ('-2' filenames) for the extra sections.
//
// Note: many checks pin exact values from the author's reference save
// (agent stats, base layouts, vehicle graphics). Against a different
// save those specific checks will fail even though the editor is fine -
// adjust the expected values to your save, or treat the table-location
// and round-trip checks as the portable core.
using System;
using System.IO;
using ApocEditor;

class Harness
{
    static int failures = 0;
    static void Check(bool cond, string msg)
    {
        Console.WriteLine((cond ? "PASS  " : "FAIL  ") + msg);
        if (!cond) failures++;
    }
    static void Main()
    {
        string srcDir = Environment.GetEnvironmentVariable("APOC_SRC");
        if (string.IsNullOrEmpty(srcDir) || !File.Exists(Path.Combine(srcDir, "UFO2P.EXE")))
        {
            Console.WriteLine("Set APOC_SRC to a folder holding UFO2P.EXE, TACP.EXE and SAVEGAME.00 (copies are made; originals are never touched).");
            Environment.Exit(2);
        }
        string work = Path.Combine(Path.GetTempPath(), "apoc-test");
        Directory.CreateDirectory(work);
        foreach (string f in new[] { "UFO2P.EXE", "TACP.EXE", "SAVEGAME.00" })
            File.Copy(Path.Combine(srcDir, f), Path.Combine(work, f), true);

        // --- EXE tables ---
        var ufo = new GameFile(Path.Combine(work, "UFO2P.EXE"));
        var tables = new ExeTables(ufo);
        Check(tables.LayoutTable == 0x143394, "UFO2P layout table at 0x143394 (got 0x" + tables.LayoutTable.ToString("X") + ")");
        Check(tables.AgentTypeTable == 0x156374, "UFO2P agent types at 0x156374 (got 0x" + tables.AgentTypeTable.ToString("X") + ")");
        Check(tables.VehicleTable == 0x18AA8C, "UFO2P vehicles at 0x18AA8C (got 0x" + tables.VehicleTable.ToString("X") + ")");

        var tac = new GameFile(Path.Combine(work, "TACP.EXE"));
        var tacTables = new ExeTables(tac);
        Check(tacTables.AgentTypeTable == 0x2FD8F8, "TACP agent types at 0x2FD8F8 (got 0x" + tacTables.AgentTypeTable.ToString("X") + ")");
        Check(tacTables.LayoutTable == -1 && tacTables.VehicleTable == -1, "TACP has no layout/vehicle tables (expected)");

        // --- savegame ---
        var saveFile = new GameFile(Path.Combine(work, "SAVEGAME.00"));
        var save = new SaveGame(saveFile);
        Check(save.Valid, "savegame validates" + (save.Valid ? "" : ": " + save.ValidationError));
        Check(save.AgentName(0).Length > 0, "agent 0 has a name (got '" + save.AgentName(0) + "')");
        Check(save.GetCurrentStat(0, 0) == 100 && save.GetCurrentStat(0, 1) == 100, "agent 0 current TU/Health read as 100/100");
        Check(save.VehicleName(0).Length > 0, "vehicle 0 has a name (got '" + save.VehicleName(0) + "')");
        Check(save.VehicleType(0) == 18 && save.VehicleOwner(0) == 0, "vehicle 0 is a Valkyrie owned by X-COM");
        // Android psi signature on agent 44 (Sergei Scharov): PsiE 0, PsiA 0, PsiD 100
        Check(save.GetCurrentStat(44, 7) == 0 && save.GetCurrentStat(44, 8) == 0 && save.GetCurrentStat(44, 9) == 100,
            "agent 44 android psi signature (E=0,A=0,D=100)");

        // --- edits: max agent 45, verify both blocks at every mapped offset ---
        byte[] before = (byte[])saveFile.Data.Clone();
        for (int s = 0; s < 10; s++) { save.SetCurrentStat(45, s, 100); save.SetBaseStat(45, s, 100); }
        int rec = save.AgentRec(45);
        bool ok = true;
        foreach (int o in SaveGame.CurrentStatOffsets) if (saveFile.Data[rec + o] != 100) ok = false;
        foreach (int o in SaveGame.BaseStatOffsets) if (saveFile.Data[rec + o] != 100) ok = false;
        if (saveFile.Data[rec + 60] != 100) ok = false; // health twin
        Check(ok, "maxing agent 45 wrote 100 to all current+base offsets (+health twin)");
        int diffs = 0; for (int i = 0; i < before.Length; i++) if (before[i] != saveFile.Data[i]) diffs++;
        Check(diffs <= 21, "maxing touched only the stat bytes (diffs=" + diffs + ")");

        // --- edits: armor on agent 45 (not deployed -> agent record only) ---
        var xcom = new int[5];
        for (int p = 0; p < 5; p++) xcom[p] = SaveGame.ArmorId(2, p);
        save.SetArmor(45, xcom);
        // agent record order: Legs(70), Body(71), LArm(73), RArm(72), Head(74)
        Check(saveFile.Data[rec + 78] == 70 && saveFile.Data[rec + 79] == 71 && saveFile.Data[rec + 80] == 73
            && saveFile.Data[rec + 81] == 72 && saveFile.Data[rec + 82] == 74, "agent 45 armor bytes = X-COM set in record order");

        // --- edits: armor mirror for a deployed agent (agent 5, unit slot 9) ---
        int rec5 = save.AgentRec(5);
        int slot = Bin.U16(saveFile.Data, rec5 + 84);
        save.SetArmor(5, xcom);
        int urec = SaveGame.UnitArrayOffset + slot * SaveGame.UnitStride;
        // unit order: LArm(73), RArm(72), Body(71), Legs(70), Head(74)
        Check(saveFile.Data[urec + 36] == 73 && saveFile.Data[urec + 37] == 72 && saveFile.Data[urec + 38] == 71
            && saveFile.Data[urec + 39] == 70 && saveFile.Data[urec + 40] == 74, "agent 5 unit-mirror armor bytes updated (slot " + slot + ")");

        // --- edits: rename vehicle, vehicle type constitution, layout open ---
        save.RenameVehicle(0, "Valkyrie Prime");
        Check(save.VehicleName(0) == "Valkyrie Prime", "vehicle renamed");
        int vrec = tables.VehicleTable + 18 * 126;
        Bin.PutU16(ufo.Data, vrec + 46, 999); ufo.Dirty = true;
        Check(Bin.U16(ufo.Data, vrec + 46) == 999, "Valkyrie constitution set to 999");
        int l4 = tables.LayoutTable + 4 * 64;
        for (int i = 0; i < 64; i++) if (ufo.Data[l4 + i] == 0) ufo.Data[l4 + i] = 1;
        bool lz = true; for (int i = 0; i < 64; i++) if (ufo.Data[l4 + i] == 0) lz = false;
        Check(lz, "layout 4 fully opened");

        // ================= v2 checks =================
        // --- agent equipment tables (both EXEs) ---
        var ufoEq = new AgentEquipTables(ufo.Data);
        Check(ufoEq.Found && ufoEq.ArmorData == 0x19C1D4, "UFO2P agent equipment: armor data at 0x19C1D4 (got 0x" + ufoEq.ArmorData.ToString("X") + ")");
        var tacEq = new AgentEquipTables(tac.Data);
        Check(tacEq.Found && tacEq.ArmorData == 0x2FFE20, "TACP agent equipment: armor data at 0x2FFE20 (got 0x" + tacEq.ArmorData.ToString("X") + ")");
        bool blocksIdentical = true;
        for (int i = 0; i < (ufoEq.GeneralData + 41 * 12) - ufoEq.PayloadData; i++)
            if (ufo.Data[ufoEq.PayloadData + i] != tac.Data[tacEq.PayloadData + i]) blocksIdentical = false;
        Check(blocksIdentical, "agent equipment blocks are byte-identical in both EXEs");

        // his existing weapon edits: Laser Sniper Gun (item 10 -> weapon 7 -> payload 7), Lawpistol (item 6 -> weapon 5 -> payload 5)
        Check(AgentEquipTables.ItemNames[10] == "Megapol Laser Sniper Gun" && ufoEq.ItemType(ufo.Data, 10) == 1 && ufoEq.ItemDataIdx(ufo.Data, 10) == 7,
            "item 10 is the Laser Sniper Gun (weapon data 7)");
        int w7 = ufoEq.WeaponRec(7), p7 = ufoEq.PayloadRec(7);
        Check(ufo.Data[w7] == 7 && Bin.U16(ufo.Data, p7 + 4) == 200 && Bin.U16(ufo.Data, p7 + 6) == 4 && ufo.Data[w7 + 3] == 250,
            "Laser Sniper payload 7: eff=7, damage=200, acc byte=4, rounds=250 (his edits)");
        Check(AgentEquipTables.ItemNames[6] == "Megapol Lawpistol" && ufoEq.ItemDataIdx(ufo.Data, 6) == 5 && Bin.U16(ufo.Data, ufoEq.PayloadRec(5) + 4) == 150,
            "Lawpistol payload 5 damage=150 (his edit)");
        // payload edit round trip in both EXEs (damage 200 -> 201 touches exactly 1 byte each)
        byte[] ufoBefore = (byte[])ufo.Data.Clone(); byte[] tacBefore = (byte[])tac.Data.Clone();
        Bin.PutU16(ufo.Data, p7 + 4, 201); Bin.PutU16(tac.Data, tacEq.PayloadRec(7) + 4, 201);
        int ud = 0, td = 0;
        for (int i = 0; i < ufo.Data.Length; i++) if (ufo.Data[i] != ufoBefore[i]) ud++;
        for (int i = 0; i < tac.Data.Length; i++) if (tac.Data[i] != tacBefore[i]) td++;
        Check(Bin.U16(ufo.Data, p7 + 4) == 201 && Bin.U16(tac.Data, tacEq.PayloadRec(7) + 4) == 201 && ud == 1 && td == 1,
            "payload damage edit round-trips in both EXEs (diffs " + ud + "/" + td + ")");
        Bin.PutU16(ufo.Data, p7 + 4, 200); Bin.PutU16(tac.Data, tacEq.PayloadRec(7) + 4, 200);

        // --- vehicle equipment tables (UFO2P) ---
        var vehEq = new VehicleEquipTables(ufo.Data);
        Check(vehEq.Found && vehEq.EquipData == 0x18BB60, "vehicle equipment at 0x18BB60 (got 0x" + vehEq.EquipData.ToString("X") + ")");
        Check(vehEq.ItemType(ufo.Data, 0) == 1, "vehicle equipment item 0 is a weapon (Bolter 4000)");
        Check(vehEq.EngineData >= 0 && (Bin.U16(ufo.Data, vehEq.EngineRec(0)) | (Bin.U16(ufo.Data, vehEq.EngineRec(0) + 2) << 16)) == 1000,
            "engine 0 power = 1000 (SD Standard)");
        Check(vehEq.GeneralData >= 0 && Bin.U16(ufo.Data, vehEq.GeneralRec(8) + 10) == 200 && Bin.U16(ufo.Data, vehEq.GeneralRec(9) + 10) == 400,
            "shield modules: Small shielding=200, Large shielding=400");

        // --- per-vehicle save stats ---
        Check(save.GetVehicleConstitution(0) == 450, "Valkyrie 1 current hull = 450 in SAVEGAME.00 (got " + save.GetVehicleConstitution(0) + ")");
        save.SetVehicleConstitution(0, 500); bool cok = save.GetVehicleConstitution(0) == 500; save.SetVehicleConstitution(0, 450);
        Check(cok, "vehicle constitution set/get round-trips");
        bool all100 = true; for (int f = 0; f < 6; f++) if (save.GetVehicleArmor(0, f) != 100) all100 = false;
        Check(all100, "Valkyrie 1 carries 100 armour on all six facings");
        save.SetVehicleArmor(0, 0, 77); bool aok = save.GetVehicleArmor(0, 0) == 77; save.SetVehicleArmor(0, 0, 100);
        Check(aok, "vehicle armour set/get round-trips");
        Check(save.GetVehicleShield(0) == 100, "Valkyrie 1 suspected-shield value = 100 (got " + save.GetVehicleShield(0) + ")");
        save.SetVehicleShield(0, 55); bool sok = save.GetVehicleShield(0) == 55; save.SetVehicleShield(0, 100);
        Check(sok, "vehicle shield set/get round-trips");

        // --- per-vehicle cityscape model image (save record +240 vs EXE type +20) ---
        Check(tables.VehicleFrameBase(19) == 559 && tables.VehicleFrameBase(24) == 839 && tables.VehicleFrameBase(18) == 503,
            "EXE type model frame bases: Hawk 559, Annihilator 839, Valkyrie 503");
        Check(save.VehicleType(18) == 24 && save.GetVehicleGraphic(18) == 559,
            "vehicle 18 is type Annihilator (24) but stores the Hawk model (frame 559) - the reported wrong-model case");
        Check(save.GetVehicleGraphic(2) == tables.VehicleFrameBase(save.VehicleType(2)),
            "Hawk Boss stored model matches its type");
        Check(tables.ModelTypeForFrameBase(559, tables.VehicleMovement(19)) == 19
           && tables.ModelTypeForFrameBase(839, tables.VehicleMovement(24)) == 24
           && tables.ModelTypeForFrameBase(0, 0) == 25 && tables.ModelTypeForFrameBase(0, 1) == 0,
            "frame base resolves to the right model within its movement class (air/ground sets both start at 0)");
        byte[] vehBefore = (byte[])saveFile.Data.Clone();
        save.SetVehicleGraphic(18, 839);
        int gDiffs = 0; bool gOnly = true;
        for (int k = 0; k < vehBefore.Length; k++) if (vehBefore[k] != saveFile.Data[k]) { gDiffs++; int rel = k - save.VehicleRec(18); if (rel < 240 || rel > 241) gOnly = false; }
        Check(save.GetVehicleGraphic(18) == 839 && gDiffs == 2 && gOnly,
            "aligning vehicle 18 model to 839 changes exactly the 2 graphic bytes at +240 (diffs=" + gDiffs + ")");
        save.SetVehicleGraphic(18, 559);
        bool gRestored = true; for (int k = 0; k < vehBefore.Length; k++) if (vehBefore[k] != saveFile.Data[k]) gRestored = false;
        Check(gRestored, "vehicle graphic restore returns the save byte-for-byte");
        bool hasFrameField = false; foreach (var vf in VehicleFields.All) if (vf.Offset == 20) hasFrameField = true;
        Check(hasFrameField, "vehicle type field list exposes the model frame base at +20");
        byte[] tBefore = (byte[])saveFile.Data.Clone();
        save.SetVehicleType(2, 24);
        int tDiffs = 0; bool tOnly = true;
        for (int k = 0; k < tBefore.Length; k++) if (tBefore[k] != saveFile.Data[k]) { tDiffs++; int rel = k - save.VehicleRec(2); if (rel != 2) tOnly = false; }
        Check(save.VehicleType(2) == 24 && tDiffs == 1 && tOnly,
            "converting Hawk Boss to Annihilator changes exactly the type byte at +2 (diffs=" + tDiffs + ")");
        save.SetVehicleType(2, 19);
        bool tRestored = true; for (int k = 0; k < tBefore.Length; k++) if (tBefore[k] != saveFile.Data[k]) tRestored = false;
        Check(tRestored, "vehicle type restore returns the save byte-for-byte");

        // --- savegame bases ---
        var bases = SaveBases.Find(saveFile.Data);
        Check(bases.Count == 2, "exactly 2 bases found in save (got " + bases.Count + ")");
        if (bases.Count == 2)
        {
            Check(bases[0].Name.Length > 0 && bases[1].Name.Length > 0, "base names read: " + bases[0].Name + " / " + bases[1].Name);
            Check(SaveBases.Cell(saveFile.Data, bases[0], 4, 2) == 16 && SaveBases.Cell(saveFile.Data, bases[1], 6, 2) == 16,
                "access lifts at base 0 (4,2) and base 1 (6,2)");
            int nz0 = 0, nz1 = 0;
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
            { if (SaveBases.Cell(saveFile.Data, bases[0], x, y) != 0) nz0++; if (SaveBases.Cell(saveFile.Data, bases[1], x, y) != 0) nz1++; }
            Check(nz0 == 22 && nz1 == 32, "occupied cells: base 0 =22, base 1 =32 (got " + nz0 + "/" + nz1 + ")");
            // NB: match against a pristine UFO2P.EXE - the v1 section above opened layout 4 in memory
            var pristine = new GameFile(Path.Combine(srcDir, "UFO2P.EXE"));
            var pristineTables = new ExeTables(pristine);
            Check(SaveBases.MatchLayout(saveFile.Data, bases[0], pristine.Data, pristineTables.LayoutTable) == 7
                && SaveBases.MatchLayout(saveFile.Data, bases[1], pristine.Data, pristineTables.LayoutTable) == 4,
                "bases match EXE layouts 7 and 4");
            // place + remove a 1x1 facility on an empty cell restores the grid exactly
            byte[] gridBefore = (byte[])saveFile.Data.Clone();
            int ex = -1, ey = -1;
            for (int y = 0; y < 8 && ex < 0; y++) for (int x = 0; x < 8; x++)
                if (SaveBases.Cell(saveFile.Data, bases[0], x, y) == 0) { ex = x; ey = y; break; }
            bool placed = SaveBases.Place(saveFile, bases[0], ex, ey, 3);
            Check(placed && SaveBases.Cell(saveFile.Data, bases[0], ex, ey) == 19, "placed facility 3 at empty cell (" + ex + "," + ey + ")");
            Check(!SaveBases.Place(saveFile, bases[0], ex, ey, 3), "placing on an occupied cell is refused");
            bool removed = SaveBases.RemoveAt(saveFile, bases[0], ex, ey);
            bool restored = removed;
            for (int i = 0; i < saveFile.Data.Length; i++) if (saveFile.Data[i] != gridBefore[i]) restored = false;
            Check(restored, "remove restores the save byte-for-byte");
        }

        // --- agent assignment ---
        Check(save.GetAssignmentType(0) == SaveGame.AssignInactive && save.GetAssignmentTarget(0) == 18,
            "agent 0 assignment: Inactive, kept target 18");
        Check(save.GetAssignmentType(1) == SaveGame.AssignVehicle && save.GetAssignmentTarget(1) == 18,
            "agent 1 assignment: Vehicle, target 18");
        bool hasBuilding39Agent = false;
        for (int i = 0; i < SaveGame.AgentCount; i++)
            if (save.AgentExists(i) && save.GetAssignmentType(i) == SaveGame.AssignBuilding && save.GetAssignmentTarget(i) == 39) hasBuilding39Agent = true;
        Check(hasBuilding39Agent, "some agent is assigned to building 39");
        Check(save.AssignmentText(1, bases).Contains(save.VehicleName(18)), "assignment text resolves vehicle name: " + save.AssignmentText(1, bases));
        byte[] aBefore = (byte[])saveFile.Data.Clone();
        save.SetAssignmentType(0, SaveGame.AssignVehicle);
        int aDiffs = 0; for (int i = 0; i < aBefore.Length; i++) if (saveFile.Data[i] != aBefore[i]) aDiffs++;
        Check(save.GetAssignmentType(0) == SaveGame.AssignVehicle && aDiffs == 1,
            "reactivating agent 0 changes exactly 1 byte (diffs=" + aDiffs + ")");
        save.SetAssignmentType(0, SaveGame.AssignInactive);

        // --- accuracy storage (agent save stats): bytes as stored ---
        Check(save.GetCurrentStat(0, 6) == 4 && save.GetBaseStat(0, 6) == 4,
            "agent 0 stored accuracy bytes are 4 (current) / 4 (base) in the reference save");

        // --- ApplyMax profile (stamina 200/200, accuracy 100/4, rest 100) ---
        {
            int ma = 2;
            byte[] mBefore = (byte[])saveFile.Data.Clone();
            save.ApplyMax(ma);
            bool valuesOk = true;
            for (int s = 0; s < 10; s++)
            {
                if (save.GetCurrentStat(ma, s) != SaveGame.MaxCurrentProfile[s] || save.GetBaseStat(ma, s) != SaveGame.MaxBaseProfile[s]) valuesOk = false;
            }
            Check(valuesOk && save.GetCurrentStat(ma, 2) == 200 && save.GetBaseStat(ma, 2) == 200
                && save.GetCurrentStat(ma, 6) == 100 && save.GetBaseStat(ma, 6) == 4,
                "ApplyMax lands the profile: stamina 200/200, accuracy 100 (current) / 4 (base), rest 100");
            var allowed = new System.Collections.Generic.HashSet<int>();
            int mrec = SaveGame.AgentArrayOffset + ma * SaveGame.AgentStride;
            foreach (int o in new int[] { 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 58, 59, 60, 62, 63, 64, 65, 66, 67, 68, 70 }) allowed.Add(mrec + o);
            bool stray = false;
            for (int i = 0; i < mBefore.Length; i++) if (saveFile.Data[i] != mBefore[i] && !allowed.Contains(i)) stray = true;
            Check(!stray, "ApplyMax changes only the agent's mapped stat bytes");
            Array.Copy(mBefore, mrec, saveFile.Data, mrec, SaveGame.AgentStride);
        }

        // --- healing (city health +60 / mission snapshot +47 vs base +59) ---
        Check(save.GetCityHealth(0) == 97 && save.IsInjured(0), "agent 0 city health = 97/100, flagged injured");
        byte[] hBefore = (byte[])saveFile.Data.Clone();
        save.HealAgent(0);
        int hDiffs = 0; bool hOnly = true;
        for (int k = 0; k < hBefore.Length; k++) if (hBefore[k] != saveFile.Data[k]) { hDiffs++; if (k != SaveGame.AgentArrayOffset + 0 * SaveGame.AgentStride + 60) hOnly = false; }
        Check(save.GetCityHealth(0) == 100 && !save.IsInjured(0) && hDiffs == 1 && hOnly,
            "healing agent 0 changes exactly the +60 city-health byte (diffs=" + hDiffs + ")");
        Check(save.GetCurrentStat(7, 1) == 41 && save.IsInjured(7), "agent 7 mission-snapshot health = 41, flagged injured");
        save.HealAgent(7);
        Check(save.GetCurrentStat(7, 1) == 100 && save.GetCityHealth(7) == 100 && !save.IsInjured(7),
            "healing agent 7 restores the snapshot byte to full as well");

        // --- Toxigun chain: item 33 -> weapon 17 (slots 21/20/19); clips via general 17/18/19 -> payloads 19/20/21 ---
        int tw = ufoEq.WeaponRec(17);
        Check(ufoEq.ItemType(ufo.Data, 33) == 1 && ufoEq.ItemDataIdx(ufo.Data, 33) == 17
            && ufo.Data[tw] == 21 && ufo.Data[tw + 1] == 20 && ufo.Data[tw + 2] == 19,
            "Toxigun weapon 17 fires payloads 21/20/19");
        Check(ufo.Data[ufoEq.GeneralRec(17)] == 19 && ufo.Data[ufoEq.GeneralRec(18)] == 20 && ufo.Data[ufoEq.GeneralRec(19)] == 21,
            "Toxigun A/B/C clips deliver payloads 19/20/21 via general records");
        Check(Bin.U16(ufo.Data, ufoEq.PayloadRec(19) + 4) == 50 && Bin.U16(ufo.Data, ufoEq.PayloadRec(20) + 4) == 65 && Bin.U16(ufo.Data, ufoEq.PayloadRec(21) + 4) == 85,
            "toxin payload damages are 50/65/85 (A/B/C)");

        // --- optional: second reference save (APOC_SRC2 dir holding '-2' filenames) ---
        string src2 = Environment.GetEnvironmentVariable("APOC_SRC2");
        if (!string.IsNullOrEmpty(src2))
        {
            var f2 = new GameFile(Path.Combine(src2, "SAVEGAME-2.00"));
            var s2 = new SaveGame(f2);
            Check(s2.GetCityHealth(35) == 87 && s2.GetCityHealth(44) == 84 && s2.GetCityHealth(49) == 79,
                "game-2 save: three injured agents at 87/84/79 city health");
            byte[] g2Before = (byte[])f2.Data.Clone();
            s2.HealAgent(35);
            int g2Diffs = 0; bool g2Only = true;
            for (int k = 0; k < g2Before.Length; k++) if (g2Before[k] != f2.Data[k]) { g2Diffs++; if (k != SaveGame.AgentArrayOffset + 35 * SaveGame.AgentStride + 60) g2Only = false; }
            Check(s2.GetCityHealth(35) == 100 && g2Diffs == 1 && g2Only,
                "game-2 heal changes exactly the +60 byte (diffs=" + g2Diffs + ")");
            Check(s2.VehicleType(18) == 24 && s2.GetVehicleGraphic(18) == 839 && s2.GetVehicleGraphic(4) == 783,
                "game-2 save: vehicle 18 graphic 839 and vehicle 4 graphic 783 (v8 fix applied)");

            // --- agent inventories (v12) ---
            Check(SaveGame.UnitArrayOffset == 176368,
                "unit/inventory array offset is 0x2B0F0 = 176368 (the v1-v11 176240 typo stays fixed)");
            Func<int, (int, int)> sizeOf = it => (ufoEq.ItemWidth(ufo.Data, it), ufoEq.ItemHeight(ufo.Data, it));
            Check(sizeOf(55) == (2, 2) && sizeOf(50) == (3, 2) && sizeOf(1) == (1, 1),
                "EXE item sizes: Medi-kit 2x2, Disruptor Shield 3x2, AP Grenade 1x1");
            int gal = 7;
            Check(s2.InventoryRecordOf(gal) == 0, "agent 7 inventory is record 0 (agent +84 link, back-reference verified)");
            Check(s2.GetSlotItemRaw(gal, 0) == 10 && s2.GetSlotItemRaw(gal, 1) == 39 &&
                  s2.GetSlotItemRaw(gal, 5) == 1 && s2.GetSlotItemRaw(gal, 6) == 1 &&
                  s2.GetSlotItemRaw(gal, 12) == 11 && s2.GetSlotItemRaw(gal, 13) == 11,
                "agent 7 loadout reads as in Apoc'd: Sniper Gun / Mind Bender / 2x AP Grenade / 2x Laser Pod");
            Check(s2.GetSlotItemRaw(gal, 26) == 55 && s2.GetSlotItemRaw(gal, 27) == 255 &&
                  s2.GetSlotItemRaw(gal, 30) == 255 && s2.GetSlotItemRaw(gal, 31) == 255,
                "agent 7 Medi-kit sits at Back Pack 4A covering 4B/5A/5B with 255s");
            Check(f2.Data[SaveGame.UnitArrayOffset + 37] == 62,
                "raw byte anchor: agent 7 unit record holds Marsec right-arm (62) at +37");
            byte[] galRecBefore = new byte[SaveGame.UnitStride];
            Array.Copy(f2.Data, SaveGame.UnitArrayOffset, galRecBefore, 0, SaveGame.UnitStride);
            Check(s2.SetSlotItem(gal, 14, 50, sizeOf) && s2.GetSlotItemRaw(gal, 14) == 50 &&
                  s2.GetSlotItemRaw(gal, 15) == 255 && s2.GetSlotItemRaw(gal, 16) == 255 &&
                  s2.GetSlotItemRaw(gal, 18) == 255 && s2.GetSlotItemRaw(gal, 19) == 255 && s2.GetSlotItemRaw(gal, 20) == 255 &&
                  s2.GetSlotItemRaw(gal, 17) == 0 && s2.GetSlotItemRaw(gal, 21) == 0,
                "placing a Disruptor Shield at Back Pack 1A marks its 3x2 footprint (1B/1C/2A/2B/2C covered, 1D/2D untouched)");
            Check(!s2.SetSlotItem(gal, 27, 1, sizeOf), "covered cell (Back Pack 4B) refuses edits");
            Check(!s2.SetSlotItem(gal, 22, 50, sizeOf), "shield at Back Pack 3A refuses: footprint would overlap the Medi-kit");
            Check(!s2.SetSlotItem(gal, 25, 50, sizeOf), "shield at Back Pack 3D refuses: 3-wide item does not fit at column D");
            Check(s2.SetSlotItem(gal, 14, 0, sizeOf) && s2.GetSlotItemRaw(gal, 15) == 0 && s2.GetSlotItemRaw(gal, 16) == 0 &&
                  s2.GetSlotItemRaw(gal, 18) == 0 && s2.GetSlotItemRaw(gal, 19) == 0 && s2.GetSlotItemRaw(gal, 20) == 0,
                "removing the shield clears its covered cells");
            bool galRestored = true;
            for (int k = 0; k < SaveGame.UnitStride; k++) if (f2.Data[SaveGame.UnitArrayOffset + k] != galRecBefore[k]) galRestored = false;
            Check(galRestored, "agent 7 record is byte-for-byte restored after place/remove round trip");
            var f1 = new GameFile(Path.Combine(src2, "SAVEGAME.00"));
            var s1 = new SaveGame(f1);
            Check(s1.InventoryRecordOf(gal) == 0 && s1.GetSlotItemRaw(gal, 0) == 10 && s1.GetSlotItemRaw(gal, 1) == 0,
                "game-1 save: agent 7 has the Sniper Gun but no Mind Bender yet");
        }

        // --- optional: second EXE pair (APOC_SRC3 dir holding UFO2P-2.EXE / TACP-2.EXE) ---
        string src3 = Environment.GetEnvironmentVariable("APOC_SRC3");
        if (!string.IsNullOrEmpty(src3))
        {
            var ufo2 = new GameFile(Path.Combine(src3, "UFO2P-2.EXE"));
            var t2 = new ExeTables(ufo2);
            Check(t2.AgentTypeTable == 0x156374,
                "second UFO2P.EXE: agent type table found at 0x156374 despite scientist skills edited 60 -> 100 (got " + t2.AgentTypeTable + ")");
            Check(t2.VehicleTable >= 0 && t2.LayoutTable >= 0,
                "second UFO2P.EXE: vehicle and layout tables found");
            var eq2 = new AgentEquipTables(ufo2.Data);
            Check(eq2.Found, "second UFO2P.EXE: agent equipment tables found");
            var tac2 = new GameFile(Path.Combine(src3, "TACP-2.EXE"));
            var tt2 = new ExeTables(tac2);
            Check(tt2.AgentTypeTable == 0x2FD8F8, "second TACP.EXE: agent type table found at 0x2FD8F8");
        }

        // --- v14 regressions ---
        {
            // Vehicle fingerprint must survive constitution edits (the old
            // exact-value check emptied the Vehicle Types tab after a hull edit).
            byte[] edited = (byte[])ufo.Data.Clone();
            int vt = tables.VehicleTable;
            Bin.PutU16(edited, vt + 18 * 126 + 46, 900);   // Valkyrie 450 -> 900
            Bin.PutU16(edited, vt + 24 * 126 + 46, 1500);  // Annihilator 700 -> 1500
            Bin.PutU16(edited, vt + 9 * 126 + 46, 4000);   // Mothership 2800 -> 4000
            string editedPath = Path.Combine(work, "UFO2P-EDITED.EXE");
            File.WriteAllBytes(editedPath, edited);
            var et = new ExeTables(new GameFile(editedPath));
            Check(et.VehicleTable == vt,
                "vehicle table still found after constitution edits (got 0x" + et.VehicleTable.ToString("X") + ")");

            // 2x2 facility set: Repair Bay, Adv Biochem, Adv Quantum, Adv Workshop.
            Check(SaveBases.IsTwoByTwo(9) && SaveBases.IsTwoByTwo(11) && SaveBases.IsTwoByTwo(13) && SaveBases.IsTwoByTwo(17)
                && !SaveBases.IsTwoByTwo(8) && !SaveBases.IsTwoByTwo(10) && !SaveBases.IsTwoByTwo(12) && !SaveBases.IsTwoByTwo(16),
                "2x2 facilities are exactly Repair/AdvBio/AdvQuantum/AdvWorkshop");

            // Marker-driven removal: even a facility not in the 2x2 list
            // must clear its companion markers, never orphan them.
            var bases2 = SaveBases.Find(saveFile.Data);
            if (bases2.Count > 0)
            {
                var b = bases2[0];
                int px = -1, py = -1;
                for (int y = 0; y <= 6 && px < 0; y++)
                    for (int x = 0; x <= 6; x++)
                        if (SaveBases.Cell(saveFile.Data, b, x, y) == 0 && SaveBases.Cell(saveFile.Data, b, x + 1, y) == 0
                            && SaveBases.Cell(saveFile.Data, b, x, y + 1) == 0 && SaveBases.Cell(saveFile.Data, b, x + 1, y + 1) == 0)
                        { px = x; py = y; break; }
                Check(px >= 0, "found an empty 2x2 area for facility place/remove test");
                if (px >= 0)
                {
                    Check(SaveBases.Place(saveFile, b, px, py, 13)
                        && SaveBases.Cell(saveFile.Data, b, px + 1, py) == 201
                        && SaveBases.Cell(saveFile.Data, b, px, py + 1) == 203
                        && SaveBases.Cell(saveFile.Data, b, px + 1, py + 1) == 202,
                        "placing Advanced Quantum Physics Lab writes anchor + 3 markers");
                    Check(SaveBases.RemoveAt(saveFile, b, px + 1, py + 1)
                        && SaveBases.Cell(saveFile.Data, b, px, py) == 0
                        && SaveBases.Cell(saveFile.Data, b, px + 1, py) == 0
                        && SaveBases.Cell(saveFile.Data, b, px, py + 1) == 0
                        && SaveBases.Cell(saveFile.Data, b, px + 1, py + 1) == 0,
                        "removing it via a marker cell clears all four cells");
                    // Hand-write a 2x2 pattern for a facility NOT in the list.
                    saveFile.Data[b.GridOffset + py * 8 + px] = 16 + 15;
                    saveFile.Data[b.GridOffset + py * 8 + px + 1] = 201;
                    saveFile.Data[b.GridOffset + (py + 1) * 8 + px] = 203;
                    saveFile.Data[b.GridOffset + (py + 1) * 8 + px + 1] = 202;
                    Check(SaveBases.RemoveAt(saveFile, b, px, py)
                        && SaveBases.Cell(saveFile.Data, b, px + 1, py) == 0
                        && SaveBases.Cell(saveFile.Data, b, px, py + 1) == 0
                        && SaveBases.Cell(saveFile.Data, b, px + 1, py + 1) == 0,
                        "removal clears markers even for a facility outside the 2x2 list");
                }
            }

            // Changed-on-disk detection.
            string probePath = Path.Combine(work, "probe.bin");
            File.WriteAllBytes(probePath, new byte[] { 1, 2, 3 });
            var probe = new GameFile(probePath);
            Check(!probe.ChangedOnDisk(), "freshly loaded file reports unchanged on disk");
            File.WriteAllBytes(probePath, new byte[] { 1, 2, 3, 4 });
            Check(probe.ChangedOnDisk(), "file changed on disk is detected");
        }

        // --- round trip through disk ---
        saveFile.SaveWithBackup(); ufo.SaveWithBackup();
        Check(File.ReadAllBytes(saveFile.Path).Length == before.Length, "savegame size unchanged after save");
        var save2 = new SaveGame(new GameFile(saveFile.Path));
        Check(save2.GetCurrentStat(45, 0) == 100 && save2.VehicleName(0) == "Valkyrie Prime", "edits persisted after reload");
        Check(Directory.GetFiles(Path.Combine(work, "ApocEditorBackups")).Length >= 2, "backups were created");

        Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : failures + " TEST(S) FAILED");
        Environment.Exit(failures == 0 ? 0 : 1);
    }
}
