// GameData.cs - X-COM Apocalypse file-format engine for ApocEditor.
// All offsets verified against the GOG build (UFO2P.EXE CRC32 0xBB0180BE,
// TACP.EXE CRC32 0x...); tables are located by signature scan with
// known-offset fast paths, and every table is signature-checked before use.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ApocEditor
{
    public static class Bin
    {
        public static ushort U16(byte[] d, int o) { return (ushort)(d[o] | (d[o + 1] << 8)); }
        public static void PutU16(byte[] d, int o, int v) { d[o] = (byte)(v & 0xFF); d[o + 1] = (byte)((v >> 8) & 0xFF); }
        public static string ReadName(byte[] d, int o, int len)
        {
            int n = 0; while (n < len && d[o + n] != 0) n++;
            return Encoding.ASCII.GetString(d, o, n);
        }
        public static void WriteName(byte[] d, int o, int len, string s)
        {
            for (int i = 0; i < len; i++) d[o + i] = 0;
            byte[] b = Encoding.ASCII.GetBytes(s);
            int n = Math.Min(b.Length, len - 1);
            Array.Copy(b, 0, d, o, n);
        }
    }

    public class GameFile
    {
        public string Path;
        public byte[] Data;
        public bool Dirty;
        DateTime loadedWriteTime;
        long loadedLength;
        public GameFile(string path)
        {
            Path = path;
            Data = File.ReadAllBytes(path);
            Stamp();
        }
        void Stamp()
        {
            var fi = new FileInfo(Path);
            loadedWriteTime = fi.LastWriteTimeUtc;
            loadedLength = fi.Length;
        }
        // True when the file on disk no longer matches what was loaded
        // (e.g. the game saved over it while the editor was open).
        public bool ChangedOnDisk()
        {
            var fi = new FileInfo(Path);
            return !fi.Exists || fi.Length != loadedLength || fi.LastWriteTimeUtc != loadedWriteTime;
        }
        public void SaveWithBackup()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path), "ApocEditorBackups");
            Directory.CreateDirectory(dir);
            string bak = System.IO.Path.Combine(dir,
                System.IO.Path.GetFileName(Path) + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak");
            File.Copy(Path, bak, true);
            File.WriteAllBytes(Path, Data);
            Dirty = false;
            Stamp();
        }
    }

    // ---------------- UFO2P.EXE / TACP.EXE tables ----------------
    public class ExeTables
    {
        public GameFile File;
        public int LayoutTable = -1;    // 16 layouts x 64 bytes (UFO2P only)
        public int AgentTypeTable = -1; // 47 types x 106 bytes (both EXEs)
        public int VehicleTable = -1;   // 33 vehicles x 126 bytes (UFO2P only)

        public static readonly string[] AgentTypeNames = {
            "X-COM Agent","X-COM Biochemist","X-COM Mechanic","X-COM Quantum Physicist",
            "Gang leader","Corporate Boss","Cult Leader","Politician","Chief of Police",
            "Corporate hood","Police","Gangster","Cultist","Building security","Android",
            "Alien Grey","Upper Class Female","Upper Class Female","Upper Class Female",
            "Upper Class Male","Upper Class Male","Upper Class Male",
            "Civilian Female","Civilian Female","Civilian Female",
            "Civilian Male","Civilian Male","Civilian Male",
            "Lower Class Male","Lower Class Male","Lower Class Male",
            "Lower Class Female","Lower Class Female","Lower Class Female",
            "Multiworm egg","Brainsucker","Multiworm","Hyperworm","Chrysalis","Anthropod",
            "Skeletoid","Spitter","Popper","Megaspawn","Psimorph","Queenspawn","Micronoid Aggregate" };

        public static readonly string[] VehicleNames = {
            "Alien Probe","Alien Scout","Alien Transporter","Alien Fast Attack Ship",
            "Alien Destroyer","Alien Assault Ship","Alien Bomber","Alien Escort",
            "Alien Battleship","Alien Mothership","Police Hovercar","Airtaxi",
            "Rescue Transport","Construction Vehicle","Airtrans","Space Liner",
            "Phoenix Hovercar","Hoverbike","Valkyrie Interceptor","Hawk Air Warrior",
            "Dimension Probe","Biotrans","Explorer","Retaliator","Annihilator",
            "Autotaxi","Autotrans","Police Car","Civilian Car","Stormdog",
            "Wolfhound APC","Blazer Turbo Bike","Griffon AFV" };

        public ExeTables(GameFile f)
        {
            File = f;
            LayoutTable = FindLayoutTable(f.Data);
            AgentTypeTable = FindAgentTypeTable(f.Data);
            VehicleTable = FindVehicleTable(f.Data);
        }

        // Vehicle type record helpers (126-byte records).
        public int VehicleRec(int t) { return VehicleTable + t * 126; }
        // Frame base of the type's cityscape model image (record +20): the sprite
        // frame index where this model's animation set starts. Air models and
        // ground models live in separate frame sets that both start at 0, so a
        // frame base only identifies a model together with the movement class.
        public int VehicleFrameBase(int t) { return VehicleTable < 0 ? -1 : Bin.U16(File.Data, VehicleRec(t) + 20); }
        public int VehicleMovement(int t) { return VehicleTable < 0 ? -1 : Bin.U16(File.Data, VehicleRec(t) + 2); }
        // Which vehicle type's model a frame base belongs to. Prefers a type with
        // the same movement class as 'movement' (0 = ground, non-zero = air),
        // because the air and ground frame sets share low numbers (0, 96...).
        public int ModelTypeForFrameBase(int frameBase, int movement)
        {
            if (VehicleTable < 0) return -1;
            int any = -1;
            for (int t = 0; t < 33; t++)
            {
                if (VehicleFrameBase(t) != frameBase) continue;
                if (any < 0) any = t;
                if (movement < 0 || (VehicleMovement(t) == 0) == (movement == 0)) return t;
            }
            return any;
        }

        // 16 layouts x 64 bytes of {0,1,2}, exactly one lift (2) per layout.
        public static int FindLayoutTable(byte[] d)
        {
            int[] known = { 0x143394 };
            foreach (int k in known) if (CheckLayouts(d, k)) return k;
            for (int o = 0; o + 16 * 64 <= d.Length; o++)
                if (CheckLayouts(d, o)) return o;
            return -1;
        }
        static bool CheckLayouts(byte[] d, int o)
        {
            if (o < 0 || o + 1024 > d.Length) return false;
            for (int l = 0; l < 16; l++)
            {
                int lifts = 0, ones = 0;
                for (int i = 0; i < 64; i++)
                {
                    byte b = d[o + l * 64 + i];
                    if (b == 2) lifts++; else if (b == 1) ones++; else if (b != 0) return false;
                }
                if (lifts != 1 || ones < 8) return false;
            }
            return true;
        }

        // Agent types: 106-byte records; record 14 (Android) has a distinctive
        // signature: speed 60/20, health 70/20, stamina 120/50, psi def 100/0.
        public static int FindAgentTypeTable(byte[] d)
        {
            int[] known = { 0x156374, 0x2FD8F8 };
            foreach (int k in known) if (CheckAgentTypes(d, k)) return k;
            byte[] sig = { 60, 20, 70, 0, 20, 0, 70, 30, 120, 50, 15, 25, 55, 30, 6, 4, 0, 0, 0, 0, 100, 0 };
            for (int i = 0; i + sig.Length <= d.Length; i++)
            {
                bool ok = true;
                for (int j = 0; j < sig.Length; j++) if (d[i + j] != sig[j]) { ok = false; break; }
                if (ok)
                {
                    int start = i - 2 - 14 * 106;
                    if (CheckAgentTypes(d, start)) return start;
                }
            }
            return -1;
        }
        static bool CheckAgentTypes(byte[] d, int o)
        {
            if (o < 0 || o + 47 * 106 > d.Length) return false;
            // Specialist pattern (edit-resilient): the Biochemist's biochemistry
            // (+32), the Mechanic's engineering (+36) and the Quantum Physicist's
            // quantum physics (+34) are each that record's strongest skill and at
            // least 30. Stock value is 60, but the user may legitimately edit
            // these (an edited EXE may have 100) - an exact-60 fingerprint
            // hid the table and emptied the Unit Types tab in v9/v10.
            if (!SpecialistSkillOk(d, o + 1 * 106, 32)) return false;
            if (!SpecialistSkillOk(d, o + 2 * 106, 36)) return false;
            if (!SpecialistSkillOk(d, o + 3 * 106, 34)) return false;
            int sane = 0;
            for (int t = 0; t < 47; t++)
            {
                byte mv = d[o + t * 106 + 62];
                if (mv > 31) return false; // movement-type byte is a small enum (values up to 20 seen on large aliens)
                if (Bin.U16(d, o + t * 106 + 4) <= 1000) sane++; // health base sane
            }
            return sane >= 40;
        }
        static bool SpecialistSkillOk(byte[] d, int rec, int skillOff)
        {
            int v = d[rec + skillOff];
            if (v < 30) return false;
            foreach (int other in new[] { 32, 34, 36 })
                if (other != skillOff && d[rec + other] > v) return false;
            return true;
        }

        // Vehicle types: 126-byte records; found via the 'VHAWK' equipment-screen
        // name in record 19, then signature-checked structurally (see below).
        public static int FindVehicleTable(byte[] d)
        {
            byte[] sig = Encoding.ASCII.GetBytes("VHAWK");
            for (int i = 0; i + sig.Length <= d.Length; i++)
            {
                bool ok = true;
                for (int j = 0; j < sig.Length; j++) if (d[i + j] != sig[j]) { ok = false; break; }
                if (ok)
                {
                    int start = i - 71 - 19 * 126;
                    if (CheckVehicles(d, start)) return start;
                }
            }
            return -1;
        }
        static bool CheckVehicles(byte[] d, int o)
        {
            if (o < 0 || o + 33 * 126 > d.Length) return false;
            // Edit-resilient structural check. Earlier versions required the
            // exact stock constitution values (Valkyrie 450, Annihilator 700,
            // Mothership 2800), which meant editing any of those hulls made
            // the table unfindable on the next load and emptied the tab.
            // Constitution is an editable field, so it can only be range-
            // checked; the table is pinned by the 'VHAWK' name anchor plus
            // the shape of all 33 records.
            int sane = 0;
            for (int t = 0; t < 33; t++)
            {
                int rec = o + t * 126;
                int constitution = Bin.U16(d, rec + 46);
                if (constitution >= 1 && constitution <= 20000) sane++;
                // Equipment-screen name at +71: printable ASCII or empty.
                for (int i = 71; i < 90 && d[rec + i] != 0; i++)
                    if (d[rec + i] < 32 || d[rec + i] > 126) return false;
            }
            if (sane < 30) return false;
            // The big alien craft stay far tougher than the Valkyrie in any
            // sane edit; require the ordering, not the stock numbers.
            int valkyrie = Bin.U16(d, o + 18 * 126 + 46);
            int annihilator = Bin.U16(d, o + 24 * 126 + 46);
            int mothership = Bin.U16(d, o + 9 * 126 + 46);
            return mothership > annihilator && annihilator > valkyrie && valkyrie >= 1;
        }
    }

    // Agent-type (Unit Stats) field definitions: (name, struct offset, size, description)
    public class TypeStatField
    {
        public string Name; public int Offset; public bool IsU16; public string Desc;
        public TypeStatField(string n, int o, bool u16, string d) { Name = n; Offset = o; IsU16 = u16; Desc = d; }
    }
    public static class TypeStatFields
    {
        public static readonly TypeStatField[] All = {
            new TypeStatField("Score value", 0, true, "Score awarded for killing a unit of this type."),
            new TypeStatField("Time Units (Speed)", 2, false, "Base Time Units. How much a unit can move and act each battlescape turn. Each stat is rolled as base + random(0..increase) when a unit is created."),
            new TypeStatField("Health", 4, true, "Base Health (hit points). How much damage the unit takes before dying."),
            new TypeStatField("Stamina", 10, false, "Base Stamina. Battlescape Energy: moving (especially running and flying) drains it; an exhausted unit must rest."),
            new TypeStatField("Reactions", 12, false, "Base Reactions. Governs reaction/opportunity fire: a unit with unused TUs and high Reactions shoots first when an enemy acts in view."),
            new TypeStatField("Strength", 14, false, "Base Strength. Carrying capacity before TU penalties, melee damage, and throwing range."),
            new TypeStatField("Bravery", 16, false, "Base Bravery. Morale: resists panicking or going berserk when allies are killed or under psionic attack. (Stored on a smaller scale than the other stats.)"),
            new TypeStatField("Psi Energy", 18, false, "Base Psi Energy. The pool spent on psionic attacks and defence."),
            new TypeStatField("Psi Attack", 20, false, "Base Psi Attack. Strength of psionic attacks (panic, stun, mind control) with a Psi-amp / Mind Bender."),
            new TypeStatField("Psi Defence", 22, false, "Base Psi Defence. Resistance to alien psionic attacks. Androids have 100 and no Psi Energy/Attack at all."),
            new TypeStatField("Accuracy", 26, false, "Base Accuracy. Chance to hit with ranged weapons."),
            new TypeStatField("Biochemistry skill", 32, false, "Base Biochemistry. Research speed in Biochemistry labs (staff types)."),
            new TypeStatField("Quantum Physics skill", 34, false, "Base Quantum Physics. Research speed in Quantum Physics labs (staff types)."),
            new TypeStatField("Engineering skill", 36, false, "Base Engineering. Manufacturing speed in Workshops (staff types)."),
        };
        // Unidentified base/inc pair offsets in the type record (shown read-only in the app):
        public static readonly int[] UnknownPairs = { 8, 24, 28, 30 };
    }

    // ---------------- Cityscape savegame ----------------
    public class SaveGame
    {
        public GameFile File;
        public const int AgentArrayOffset = 134506;  // 180 records x 206 bytes
        public const int AgentStride = 206;
        public const int AgentCount = 180;
        public const int VehicleArrayOffset = 33136; // 71 records x 630 bytes
        public const int VehicleStride = 630;
        public const int VehicleCount = 71;
        public const int UnitArrayOffset = 176368;   // 0x2B0F0, 158-byte unit/inventory records
        // (v1-v11 carried a typo here - 176240 = 0x2B070 - so the Agents tab's
        // armor mirror wrote 128 bytes early. Caught Nov 15 2026 when the
        // Agent Inventory work re-anchored this array from Apoc'd's own
        // offset display; the harness now pins the constant to the raw
        // bytes of real records.)
        public const int UnitStride = 158;

        public bool Valid;
        public string ValidationError;

        public SaveGame(GameFile f)
        {
            File = f;
            Valid = Validate(f.Data, out ValidationError);
        }
        static bool Validate(byte[] d, out string err)
        {
            err = null;
            if (d.Length < AgentArrayOffset + AgentCount * AgentStride) { err = "File too small to be a cityscape save."; return false; }
            if (d.Length < VehicleArrayOffset + VehicleCount * VehicleStride) { err = "File too small for the vehicle array."; return false; }
            // First vehicle should be a named vehicle with a sane type index.
            int t = Bin.U16(d, VehicleArrayOffset + 2);
            if (t > 32) { err = "Vehicle array signature mismatch - not a compatible save."; return false; }
            if (d[VehicleArrayOffset + 4] == 0) { err = "Vehicle array signature mismatch - not a compatible save."; return false; }
            return true;
        }

        public int AgentRec(int i) { return AgentArrayOffset + i * AgentStride; }
        public string AgentName(int i) { return Bin.ReadName(File.Data, AgentRec(i), 22); }
        public bool AgentExists(int i) { return File.Data[AgentRec(i)] != 0; }

        // Two stat blocks live in each agent record (verified by range fingerprinting
        // against the EXE type table and by the Android psi signature):
        //  "Current" block - the values the game displays and uses day to day.
        //  "Base" block    - the second copy (the block Apoc'd's BETA savegame editing works on, which is why
        //                    its savegame stat changes often don't show in-game).
        // Stat order in both: TU, Health, Stamina, Reactions, Strength, Bravery,
        // Accuracy, Psi Energy, Psi Attack, Psi Defence.
        public static readonly int[] CurrentStatOffsets = { 46, 47, 48, 49, 50, 51, 52, 53, 54, 55 };
        public static readonly int[] BaseStatOffsets = { 58, 59, 62, 63, 64, 65, 70, 66, 67, 68 };
        // Note: Base-block Health also has a twin byte at +60 (current HP mirror); the
        // editor writes +59 and +60 together.
        public static readonly string[] StatNames = {
            "Time Units", "Health", "Stamina", "Reactions", "Strength",
            "Bravery", "Accuracy", "Psi Energy", "Psi Attack", "Psi Defence" };
        public static readonly string[] StatDescriptions = {
            "Time Units (TU): how much the agent can do in one battlescape turn - moving, shooting, using items. Also the agent's 'Speed' when generating the unit.",
            "Health: hit points. At zero the agent dies. Wounded agents heal over time at base; current Health can be below the base value while recovering.",
            "Stamina: battlescape Energy. Running, flying and heavy activity drain it; an exhausted agent must stand and rest to recover it.",
            "Reactions: governs reaction fire. An agent who ends the turn with TUs spare may automatically shoot at enemies that move or fire in view - higher Reactions (and more spare TUs) means they shoot first.",
            "Strength: carrying capacity. Heavy equipment slows a weak agent down (fewer effective TUs); also melee damage and throwing distance.",
            "Bravery: morale. High-Bravery agents are far less likely to panic or go berserk when squadmates are killed, and resist psionic panic attacks.",
            "Accuracy: base chance to hit with ranged weapons, before weapon accuracy and range modifiers. The two blocks store it DIFFERENTLY: the Current block holds the value itself (100 = max); the Base block holds it inverted, 100 - value, so maxed is a stored 4 (the Apoc'd convention). The Max buttons write Current 100 / Base 4. A Base byte of 100 means ~0% - soldiers stored at 100 in both blocks shot but never hit.",
            "Psi Energy: the pool spent when using psionic powers. Androids have none.",
            "Psi Attack: strength of psionic attacks (panic, stun, control) made with a Mind Bender. Useless without Psi Energy. Androids have none.",
            "Psi Defence: resistance to alien psionic attacks. Androids are effectively immune (100) but can never attack psionically." };

        public int GetCurrentStat(int agent, int stat) { return File.Data[AgentRec(agent) + CurrentStatOffsets[stat]]; }
        public void SetCurrentStat(int agent, int stat, int v)
        { File.Data[AgentRec(agent) + CurrentStatOffsets[stat]] = (byte)v; File.Dirty = true; }

        // Accuracy (stat index 6) is stored DIFFERENTLY in the two blocks -
        // verified against reference agents: the CURRENT block holds the value itself (maxed =
        // 100), while the BASE block holds it inverted, 100 - value, so a
        // maxed agent carries a Base byte of 4 (the Apoc'd convention). His
        // 100/100 test failed on the Base byte: soldiers stored 100 in BOTH
        // blocks showed no accuracy bar and shot without hitting. (An earlier
        // build inverted BOTH blocks - wrong; the blocks are not the same.)
        // The stat boxes show the stored bytes, exactly as in his reference
        // screenshot, so a maxed agent reads Current 100 / Base 4.

        // The Max profiles: Stamina maxes at 200 in both
        // blocks, Accuracy at 100 (Current) / 4 (Base), everything else 100.
        // Order: [TU, Health, Stamina, Reactions, Strength, Bravery, Accuracy,
        //         Psi Energy, Psi Attack, Psi Defence]
        public static readonly int[] MaxCurrentProfile = { 100, 100, 200, 100, 100, 100, 100, 100, 100, 100 };
        public static readonly int[] MaxBaseProfile = { 100, 100, 200, 100, 100, 100, 4, 100, 100, 100 };
        public void ApplyMax(int agent)
        {
            for (int s = 0; s < 10; s++)
            {
                SetCurrentStat(agent, s, MaxCurrentProfile[s]);
                SetBaseStat(agent, s, MaxBaseProfile[s]);
            }
        }
        public int GetBaseStat(int agent, int stat) { return File.Data[AgentRec(agent) + BaseStatOffsets[stat]]; }
        public void SetBaseStat(int agent, int stat, int v)
        {
            int rec = AgentRec(agent);
            File.Data[rec + BaseStatOffsets[stat]] = (byte)v;
            if (stat == 1) File.Data[rec + 60] = (byte)v; // health twin byte
            File.Dirty = true;
        }

        // Health and healing. The base block's health (+59) is the agent's FULL
        // health. The byte at +60 is the agent's CURRENT health in the city -
        // it drops when the agent is wounded (in one reference save exactly
        // three agents sit below full, with every other health byte at 100). The current stat block's health (+47) is a second current-
        // health byte (the mission snapshot - it reads low for agents who took
        // a beating in their last battle). Restoring health sets BOTH current
        // bytes to the full (base) value, so the agent is whole under either
        // reading; nothing else in the record is touched.
        public int GetCityHealth(int agent) { return File.Data[AgentRec(agent) + 60]; }
        public bool IsInjured(int agent)
        {
            int full = GetBaseStat(agent, 1);
            return full > 0 && (GetCityHealth(agent) < full || GetCurrentStat(agent, 1) < full);
        }
        public void HealAgent(int agent)
        {
            int full = GetBaseStat(agent, 1);
            if (full <= 0) return;
            SetCurrentStat(agent, 1, full);
            SetBaseStat(agent, 1, full); // writes +59 (unchanged) and the +60 city-health twin
        }

        // Armor: agent record bytes +78..+82 in order Legs, Body, Left Arm, Right Arm, Head.
        // Mirrored in the deployed-unit record at +36..+40 in order Left, Right, Body, Legs, Head.
        public static readonly string[] ArmorPieceNames = {
            "None",
            "Megapol Leg Armor", "Megapol Body Armor", "Megapol Right Arm Armor", "Megapol Left Arm Armor", "Megapol Head Armor",
            "Marsec Leg Armor", "Marsec Body Armor", "Marsec Right Arm Armor", "Marsec Left Arm Armor", "Marsec Head Armor / Flight unit note",
            "X-COM Disruptor Leg Shields", "X-COM Disruptor Body Shield", "X-COM Disruptor Right Arm Shield", "X-COM Disruptor Left Arm Shield", "X-COM Disruptor Head Shield" };
        // equipment id for (set, piece): sets 0=Megapol(60),1=Marsec(65),2=X-COM(70); pieces 0=Legs,1=Body,2=RArm,3=LArm,4=Head
        public static int ArmorId(int set, int piece) { return set < 0 ? 0 : 60 + set * 5 + piece; }
        public static void ArmorIdDecode(int id, out int set, out int piece)
        {
            if (id >= 60 && id <= 74) { set = (id - 60) / 5; piece = (id - 60) % 5; }
            else { set = -1; piece = -1; }
        }
        static readonly int[] AgentArmorOrder = { 0, 1, 2, 3, 4 };       // record order: Legs, Body, LArm, RArm, Head -> piece idx mapping below
        static readonly int[] PieceFromAgentByte = { 0, 1, 3, 2, 4 };    // agent byte k -> piece index
        static readonly int[] PieceFromUnitByte = { 3, 2, 1, 0, 4 };     // unit byte k -> piece index

        public int GetArmorPiece(int agent, int piece)
        {
            int rec = AgentRec(agent);
            for (int k = 0; k < 5; k++)
                if (PieceFromAgentByte[k] == piece) return File.Data[rec + 78 + k];
            return 0;
        }
        public void SetArmor(int agent, int[] pieceIds) // pieceIds indexed by piece 0..4
        {
            var d = File.Data; int rec = AgentRec(agent);
            for (int k = 0; k < 5; k++) d[rec + 78 + k] = (byte)pieceIds[PieceFromAgentByte[k]];
            int slot = Bin.U16(d, rec + 84);
            if (slot != 0xFFFF && UnitArrayOffset + slot * UnitStride + UnitStride <= d.Length)
            {
                int urec = UnitArrayOffset + slot * UnitStride;
                for (int k = 0; k < 5; k++) d[urec + 36 + k] = (byte)pieceIds[PieceFromUnitByte[k]];
            }
            File.Dirty = true;
        }

        // ---- Agent inventories (what each agent carries) ----
        // The 158-byte unit records ARE the inventory records (Apoc'd's
        // "Agent Inventories" section; the anchor was Apoc'd's own offset
        // display - Back Pack 1A of inventory record 0 sits at file offset
        // 176384 = UnitArrayOffset + 16 - showing value 0x32 = item 50,
        // Personal Disruptor Shield). Record layout:
        //   +0   u16 agent index (back-reference)
        //   +2   34 item bytes, one per slot, in SlotNames order; value =
        //        EXE equipment-item index (0 = Empty, 87 items), or 255 for
        //        a backpack cell covered by a multi-cell item
        //   +36  armor mirror (5 bytes, see SetArmor)
        //   +41  34 Ammo bytes (rounds/charge stored with the item in that
        //        slot - a full Lawpistol Clip reads 16, a Laser Pod reads
        //        its charge level)
        //   +75  34 Weapon Type bytes (usually 0)
        //   +109.. unit/battlescape state (not inventory)
        // An agent's record index is the u16 at agent record +84 (the same
        // field the armor mirror uses); agents never deployed have 0xFFFF
        // there and no record. Backpack slots 14..33 form a 4-wide (A-D) by
        // 5-tall (rows 1-5) grid; an item of width w and height h placed at
        // a slot covers w*h cells, its origin holding the item index and
        // the rest 255. Sizes come from the EXE item records (+8/+9) and
        // were validated cell-for-cell against reference saves.
        public static readonly string[] SlotNames = {
            "Right Hand", "Left Hand", "Right Leg", "Left Leg",
            "Right Belt 1", "Right Belt 2", "Right Belt 3", "Right Belt 4",
            "Left Belt 1", "Left Belt 2", "Left Belt 3", "Left Belt 4",
            "Right Shoulder", "Left Shoulder",
            "Back Pack 1A", "Back Pack 1B", "Back Pack 1C", "Back Pack 1D",
            "Back Pack 2A", "Back Pack 2B", "Back Pack 2C", "Back Pack 2D",
            "Back Pack 3A", "Back Pack 3B", "Back Pack 3C", "Back Pack 3D",
            "Back Pack 4A", "Back Pack 4B", "Back Pack 4C", "Back Pack 4D",
            "Back Pack 5A", "Back Pack 5B", "Back Pack 5C", "Back Pack 5D" };
        public const int SlotCount = 34;
        public const int BackpackFirstSlot = 14;

        public int UnitRec(int slot) { return UnitArrayOffset + slot * UnitStride; }
        // The agent's inventory record index, or -1 when the agent has none
        // (never deployed) or the link does not check out both ways.
        public int InventoryRecordOf(int agent)
        {
            int slot = Bin.U16(File.Data, AgentRec(agent) + 84);
            if (slot == 0xFFFF) return -1;
            int u = UnitRec(slot);
            if (u + UnitStride > File.Data.Length) return -1;
            if (Bin.U16(File.Data, u) != agent) return -1;
            return slot;
        }
        public int GetSlotItemRaw(int agent, int slot) // 0..86, or 255 = covered cell
        {
            int r = InventoryRecordOf(agent); if (r < 0) return 0;
            return File.Data[UnitRec(r) + 2 + slot];
        }
        public int GetSlotAmmo(int agent, int slot)
        {
            int r = InventoryRecordOf(agent); if (r < 0) return 0;
            return File.Data[UnitRec(r) + 41 + slot];
        }
        public int GetSlotWeaponType(int agent, int slot)
        {
            int r = InventoryRecordOf(agent); if (r < 0) return 0;
            return File.Data[UnitRec(r) + 75 + slot];
        }
        public void SetSlotAmmo(int agent, int slot, int v)
        {
            int r = InventoryRecordOf(agent); if (r < 0) return;
            File.Data[UnitRec(r) + 41 + slot] = (byte)v; File.Dirty = true;
        }
        public void SetSlotWeaponType(int agent, int slot, int v)
        {
            int r = InventoryRecordOf(agent); if (r < 0) return;
            File.Data[UnitRec(r) + 75 + slot] = (byte)v; File.Dirty = true;
        }
        // Cells covered by an item of size w x h whose origin (top-left) is
        // the given backpack slot; null when it cannot fit the 4x5 grid.
        static List<int> BackpackCells(int slot, int w, int h)
        {
            if (w < 1 || h < 1) return null;
            int rel = slot - BackpackFirstSlot;
            int row = rel / 4, col = rel % 4;
            if (col + w > 4 || row + h > 5) return null;
            var cells = new List<int>();
            for (int dr = 0; dr < h; dr++)
                for (int dc = 0; dc < w; dc++)
                    cells.Add(BackpackFirstSlot + (row + dr) * 4 + (col + dc));
            return cells;
        }
        // Change the item in one slot. itemSize maps an EXE item index to
        // its backpack (width, height); pass null when the EXE tables are
        // not loaded (multi-cell items are then treated as 1x1 and existing
        // multi-cell footprints are left untouched). Returns false when the
        // change is refused: no inventory record, the slot is a covered
        // cell, or the new item's backpack footprint does not fit / would
        // overlap another item. On success the old item's covered cells are
        // cleared and the new item's are marked 255, exactly as stored.
        public bool SetSlotItem(int agent, int slot, int item, Func<int, (int, int)> itemSize)
        {
            int r = InventoryRecordOf(agent); if (r < 0) return false;
            var d = File.Data; int u = UnitRec(r);
            int cur = d[u + 2 + slot];
            if (cur == 255) return false; // covered cell, not an origin
            if (cur == item) return true;
            var oldCells = new List<int> { slot };
            if (slot >= BackpackFirstSlot && cur >= 1 && cur <= 86 && itemSize != null)
            {
                var (ow, oh) = itemSize(cur);
                var oc = BackpackCells(slot, ow, oh);
                if (oc != null) oldCells = oc;
            }
            var newCells = new List<int> { slot };
            if (slot >= BackpackFirstSlot && item >= 1 && item <= 86)
            {
                var (nw, nh) = itemSize != null ? itemSize(item) : (1, 1);
                var nc = BackpackCells(slot, nw, nh);
                if (nc == null) return false; // does not fit the grid here
                foreach (int c in nc)
                {
                    if (c == slot) continue;
                    if (oldCells.Contains(c)) continue; // freed by removing the old item
                    if (d[u + 2 + c] != 0) return false; // occupied / covered by another item
                }
                newCells = nc;
            }
            foreach (int c in oldCells) if (c != slot) d[u + 2 + c] = 0;
            d[u + 2 + slot] = (byte)item;
            foreach (int c in newCells) if (c != slot) d[u + 2 + c] = 255;
            File.Dirty = true;
            return true;
        }

        // Assignment (decoded Nov 2026 with Apoc'd's field view as cross-check):
        //  +125 assignment type: 1 = Building, 3 = Vehicle, 255 = Inactive.
        //       An Inactive agent belongs nowhere and does NOT appear in any
        //       in-game roster, even though the record is fully intact - this
        //       is what can hide an agent from every roster (found via Apoc'd).
        //  +126 u16 target: building index for type 1,
        //       vehicle index for type 3.
        //  +128 u16 home/target building (39 in all of his sampled agents).
        // The target is kept when an agent goes Inactive, so reactivating is
        // normally just restoring the type byte.
        public const int AssignBuilding = 1;
        public const int AssignVehicle = 3;
        public const int AssignInactive = 255;
        public int GetAssignmentType(int agent) { return File.Data[AgentRec(agent) + 125]; }
        public int GetAssignmentTarget(int agent) { return Bin.U16(File.Data, AgentRec(agent) + 126); }
        public int GetAssignmentHome(int agent) { return Bin.U16(File.Data, AgentRec(agent) + 128); }
        public void SetAssignmentType(int agent, int type)
        { File.Data[AgentRec(agent) + 125] = (byte)type; File.Dirty = true; }
        // Human-readable assignment, resolving names where the save provides them:
        // vehicle names come from this save's vehicle records; a building target
        // that matches one of the player's bases shows that base's name.
        public string AssignmentText(int agent, List<SaveBase> bases)
        {
            int type = GetAssignmentType(agent);
            int target = GetAssignmentTarget(agent);
            if (type == AssignInactive)
                return "INACTIVE - not assigned anywhere (will not appear in-game). Kept target: " + VehicleTargetText(target) + " / " + BuildingTargetText(target, bases);
            if (type == AssignVehicle)
                return "Vehicle - " + VehicleTargetText(target);
            if (type == AssignBuilding)
                return "Building - " + BuildingTargetText(target, bases);
            return "Unknown assignment type " + type + " (target #" + target + ")";
        }
        public string VehicleTargetText(int target)
        {
            if (target >= 0 && target < VehicleCount)
            {
                string vn = VehicleName(target);
                if (!string.IsNullOrEmpty(vn)) return vn + " (vehicle " + target + ")";
            }
            return "vehicle #" + target;
        }
        public string BuildingTargetText(int target, List<SaveBase> bases)
        {
            if (bases != null)
                foreach (var b in bases)
                    if (b.BuildingIndex == target) return b.Name + " (building " + target + ")";
            return "building #" + target;
        }

        public int VehicleRec(int i) { return VehicleArrayOffset + i * VehicleStride; }
        public string VehicleName(int i) { return Bin.ReadName(File.Data, VehicleRec(i) + 4, 22); }
        public int VehicleType(int i) { return Bin.U16(File.Data, VehicleRec(i) + 2); }
        public void SetVehicleType(int i, int t) { Bin.PutU16(File.Data, VehicleRec(i) + 2, t); File.Dirty = true; }
        public int VehicleOwner(int i) { return Bin.U16(File.Data, VehicleRec(i) + 298); }
        public void RenameVehicle(int i, string name)
        { Bin.WriteName(File.Data, VehicleRec(i) + 4, 22, name); File.Dirty = true; }

        // Per-vehicle state stored in the savegame (verified against his fleet):
        //  +300 current constitution (hull): starts at the type's constitution,
        //       drops with damage (his Valkyrie read 354 in the morning save and
        //       450 after repair in the evening save), can exceed the type value.
        //  +378.. six armour values, one per facing, in the same order as the
        //       type table (Rear, Top, Right, Left, Bottom, Front). They start
        //       as a copy of the type's armour but are stored per vehicle -
        //       his front-line craft carry 100 per facing here.
        //  +376 a value that is 100 on his shield-era front-line craft and 0 on
        //       most others; it changed 0 -> 100 during a day's operations on
        //       three craft, so it is most likely shield charge/strength. It is
        //       labelled 'suspected' in the UI until confirmed in-game.
        public int GetVehicleConstitution(int i) { return Bin.U16(File.Data, VehicleRec(i) + 300); }
        public void SetVehicleConstitution(int i, int v) { Bin.PutU16(File.Data, VehicleRec(i) + 300, v); File.Dirty = true; }
        public static readonly string[] FacingNames = { "Rear", "Top", "Right", "Left", "Bottom", "Front" };
        public int GetVehicleArmor(int i, int facing) { return Bin.U16(File.Data, VehicleRec(i) + 378 + facing * 2); }
        public void SetVehicleArmor(int i, int facing, int v) { Bin.PutU16(File.Data, VehicleRec(i) + 378 + facing * 2, v); File.Dirty = true; }
        public int GetVehicleShield(int i) { return Bin.U16(File.Data, VehicleRec(i) + 376); }
        public void SetVehicleShield(int i, int v) { Bin.PutU16(File.Data, VehicleRec(i) + 376, v); File.Dirty = true; }
        // Cityscape model image: each vehicle record stores the frame base of the
        // model it is DRAWN with, copied from its vehicle type when the craft was
        // created (EXE vehicle type record +20). The game renders the stored copy,
        // NOT the current type - so a craft whose type was changed after creation
        // (e.g. a Hawk converted to an Annihilator) keeps the old model's image
        // until this value is aligned to the type's frame base.
        public int GetVehicleGraphic(int i) { return Bin.U16(File.Data, VehicleRec(i) + 240); }
        public void SetVehicleGraphic(int i, int v) { Bin.PutU16(File.Data, VehicleRec(i) + 240, v); File.Dirty = true; }
    }

    // Vehicle type (EXE) field definitions: (name, offset, description)
    public class VehicleField
    {
        public string Name; public int Offset; public string Desc;
        public VehicleField(string n, int o, string d) { Name = n; Offset = o; Desc = d; }
    }
    public static class VehicleFields
    {
        public static readonly VehicleField[] All = {
            new VehicleField("Manufacturer", 0, "Manufacturer organisation index. Cosmetic for most purposes."),
            new VehicleField("Movement type", 2, "How the craft moves (road, hover, flying, dimension-capable flight). Changing this can break a craft's behaviour - edit with care."),
            new VehicleField("Model image (frame base)", 20, "Where this type's cityscape model image starts in the sprite frame set - this is the value copied into each new craft's savegame record, and the stored copy is what the game actually draws. Air and ground models use separate frame sets that both start at 0. Leave this at the stock value unless you know exactly which frame block you are pointing at - a wrong value draws the wrong model or a slice of one. To change the model of an EXISTING craft, use the model selector on the 'Ships - Your Vehicles (savegame)' tab instead."),
            new VehicleField("Acceleration", 22, "Cityscape acceleration. Higher = reaches top speed faster and dodges better. NOTE: for the human city craft (Valkyrie, Hawk, cars) this is 0 in the stock data - their speed comes from the fitted engine equipment. It is used directly by alien and dimension-capable craft."),
            new VehicleField("Dimension travel", 24, "Non-zero = the craft can travel to the Alien Dimension (X-COM dimension craft and all alien ships). Zero for ordinary city craft."),
            new VehicleField("Top speed", 26, "Cityscape top speed. Same engine note as Acceleration: stock human craft store 0 here and take their speed from their engine; alien/dimension craft use this value."),
            new VehicleField("Constitution (hull)", 46, "Hull hit points. When a craft's damage reaches its Constitution it is destroyed. This is THE ship stat to raise for survivability."),
            new VehicleField("Crash constitution", 48, "Residual hull value used in crash/forced-landing calculations."),
            new VehicleField("Weight", 50, "Craft weight. Affects crash outcomes and physics; little reason to change."),
            new VehicleField("Armour - Rear", 52, "Damage reduction for hits on the rear facing. Armour subtracts from every hit on that facing."),
            new VehicleField("Armour - Top", 54, "Damage reduction for hits from above."),
            new VehicleField("Armour - Right", 56, "Damage reduction for hits on the right facing."),
            new VehicleField("Armour - Left", 58, "Damage reduction for hits on the left facing."),
            new VehicleField("Armour - Bottom", 60, "Damage reduction for hits from below."),
            new VehicleField("Armour - Front", 62, "Damage reduction for hits on the front facing."),
            new VehicleField("Passenger capacity", 64, "How many agents the craft can carry (in addition to crew). Raise this to carry bigger squads in one craft."),
            new VehicleField("Aggressiveness", 66, "AI behaviour weight for computer-controlled craft of this type."),
            new VehicleField("Score value", 68, "Score awarded when this craft is destroyed (negative consequences apply for civilian craft)."),
        };
    }

    // ---------------- Agent equipment tables (present in BOTH EXEs) ----------------
    // One contiguous block (verified against the GOG build, cross-checked with
    // OpenApoc's extractor structures):
    //   payloads 44 x 38B | armor 15 x 10B | weapons 36 x 16B | equipment 87 x 18B | general 41 x 12B
    // The block is anchored on the armor table (found by its body-part cycle).
    public class AgentEquipTables
    {
        public int ArmorData = -1;   // 15 x 10
        public int PayloadData = -1; // 44 x 38  (= ArmorData - 1672)
        public int WeaponData = -1;  // 36 x 16  (= ArmorData + 150)
        public int EquipData = -1;   // 87 x 18  (= ArmorData + 726)
        public int GeneralData = -1; // 41 x 12  (= EquipData + 87*18)
        public bool Found { get { return ArmorData >= 0; } }

        public AgentEquipTables(byte[] d)
        {
            ArmorData = FindArmorData(d);
            if (ArmorData >= 0)
            {
                PayloadData = ArmorData - 1672;
                WeaponData = ArmorData + 150;
                EquipData = ArmorData + 726;
                GeneralData = EquipData + 87 * 18;
            }
        }
        public static int FindArmorData(byte[] d)
        {
            int[] known = { 0x19C1D4, 0x2FFE20 };
            foreach (int k in known) if (CheckArmor(d, k)) return k;
            for (int o = 0; o + 150 <= d.Length; o++)
                if (CheckArmor(d, o)) return o;
            return -1;
        }
        static bool CheckArmor(byte[] d, int o)
        {
            if (o < 1672 || o + 726 + 87 * 18 + 41 * 12 > d.Length) return false;
            for (int k = 0; k < 15; k++)
                if (d[o + k * 10 + 3] != k % 5) return false;      // body part cycles 0..4
            int megapol = d[o + 4], xcom = d[o + 10 * 10 + 4];
            if (megapol < 25 || megapol > 70) return false;        // Megapol leg protection 42
            if (xcom < 45 || xcom > 100) return false;             // X-COM leg protection 65
            int dm = d[o + 5]; if (dm < 5 || dm > 30) return false; // damage modifier index
            return true;
        }

        public int ItemRec(int item) { return EquipData + item * 18; }
        public int ItemType(byte[] d, int item) { return d[ItemRec(item) + 2]; }       // 0 armor, 1 weapon, 2 general, 4 empty
        public int ItemDataIdx(byte[] d, int item) { return d[ItemRec(item) + 3]; }
        // Backpack footprint of an item, in cells (verified against reference
        // saves: a 2x2 Medi-kit covers its other three cells with 255s, and
        // every origin's covered cells match these sizes exactly).
        public int ItemWidth(byte[] d, int item) { return d[ItemRec(item) + 8]; }
        public int ItemHeight(byte[] d, int item) { return d[ItemRec(item) + 9]; }
        public int WeaponRec(int w) { return WeaponData + w * 16; }
        public int PayloadRec(int p) { return PayloadData + p * 38; }
        public int ArmorRec(int a) { return ArmorData + a * 10; }
        public int GeneralRec(int g) { return GeneralData + g * 12; }

        public static readonly string[] ItemNames = {
            "Empty","Megapol AP Grenade","Megapol Stun Grenade","Megapol Smoke Grenade","Marsec Proximity Mine",
            "Marsec High Explosive","Megapol Lawpistol","Megapol Lawpistol Clip","Marsec M4000 Machine Gun","Marsec M4000 Gun Clip",
            "Megapol Laser Sniper Gun","Megapol Laser Pod","Megapol Auto Cannon","Auto Cannon AP Clip","Auto Cannon HE Clip",
            "Auto Cannon IN Clip","Megapol Plasma Gun","Megapol Plasma Pod","Marsec Heavy Launcher","Launcher AG Missile",
            "Launcher HE Missile","Launcher IN Missile","Marsec MiniLauncher","MiniLauncher AG Missile","MiniLauncher HE Missile",
            "MiniLauncher IN Missile","Megapol Stun Grapple","Alien Gas Grenade","Tracker Gun Clip","Tracker Gun",
            "Multi-Tracker","Psi-Grenade","ForceWeb","Toxigun","Toxigun A-Clip","Toxigun B-Clip",
            "Toxigun C-Clip","Dimension Destabiliser","Mind Shield","Mind Bender","Alien Detector",
            "Disruptor Gun","Devastator Cannon","Boomeroid","Power Sword","Brainsucker Launcher",
            "Entropy Launcher","Dimension Missile Launcher","Dimension Missile","Vortex Mine","Personal Disruptor Shield",
            "Personal Teleporter","Personal Cloaking Field","Dimension Force Field","Energy Pod","Medi-kit",
            "Motion scanner","Brainsucker Pod","Entropy Pod","Incendiary Grenade","Megapol Leg Armor",
            "Megapol Body Armor","Megapol Right Arm Armor","Megapol Left Arm Armor","Megapol Helmet","Marsec Leg Units",
            "Marsec Body Unit","Marsec Right Arm Unit","Marsec Left Arm Unit","Marsec Head Unit","X-COM Leg Shields",
            "X-COM Body Shield","X-COM Right Arm Shield","X-COM Left Arm Shield","X-COM Head Shield","Psimorph's mindbender",
            "Megaspawn's disruptor","Megaspawn's  launcher","Spitter's vomit funnel","Multiworm's spit","Alien egg's vomit tube",
            "Hyperworm's bite","Queenspawn's tentacles","Popper's bomb","Psiclone","Elerium Pod","Alien Artifact" };
        // payload u16 fields other than accuracy (accuracy @+6 is stored inverted
        // and gets its own editor control): names paired with byte offsets.
        public static readonly string[] PayloadFieldNames = {
            "Projectile speed", "Damage", "Fire delay", "Guided", "Turn rate",
            "Range", "Time to live", "Damage type", "Trigger type" };
        public static readonly int[] PayloadFieldOffsets = { 0, 4, 8, 12, 14, 16, 18, 32, 34 };
    }

    // ---------------- Vehicle equipment tables (UFO2P.EXE only) ----------------
    // cequip items 48 x 24B | vehicle weapons 25 x 34B | engines 11 x 6B | general 13 x 18B
    public class VehicleEquipTables
    {
        public int EquipData = -1;   // 48 x 24
        public int WeaponData = -1;  // 25 x 34 (= EquipData + 48*24)
        public int EngineData = -1;  // 11 x 6
        public int GeneralData = -1; // 13 x 18 (= EngineData + 66)
        public const int WeaponCount = 25;
        public bool Found { get { return EquipData >= 0; } }

        public VehicleEquipTables(byte[] d)
        {
            EquipData = FindEquip(d);
            if (EquipData < 0) return;
            WeaponData = EquipData + 48 * 24;
            EngineData = FindEngines(d, WeaponData);
            if (EngineData >= 0) GeneralData = FindGeneral(d, EngineData);
        }
        public static int FindEquip(byte[] d)
        {
            int[] known = { 0x18BB60 };
            foreach (int k in known) if (CheckEquip(d, k)) return k;
            for (int o = 0; o + 48 * 24 <= d.Length; o++)
                if (CheckEquip(d, o)) return o;
            return -1;
        }
        static bool CheckEquip(byte[] d, int o)
        {
            if (o < 0 || o + 48 * 24 + 25 * 34 > d.Length) return false;
            // record type bytes: 0=engine, 1=weapon, 2=general (verified layout of the item list)
            if (d[o + 0 * 24] != 1) return false;   // Bolter 4000 - weapon
            if (d[o + 18 * 24] != 0) return false;  // SD Standard - engine
            if (d[o + 24 * 24] != 1) return false;  // 40mm Turret - ground weapon
            if (d[o + 30 * 24] != 0) return false;  // Metro Roadhog - engine
            if (d[o + 35 * 24] != 2) return false;  // Light Weapons Control - general
            if (d[o + 47 * 24] != 2) return false;  // Dimension Shifter - general
            for (int k = 0; k < 48; k++) { byte t = d[o + k * 24]; if (t > 2) return false; }
            return true;
        }
        static int FindEngines(byte[] d, int weaponsStart)
        {
            // 11 records x 6B: power u32 (SD series 1000..32000 doubling, then Metro 200..1000), top speed u16 small
            for (int o = weaponsStart + 34 * 20; o < weaponsStart + 34 * 28 && o + 66 <= d.Length; o++)
            {
                bool ok = true;
                for (int k = 0; k < 11; k++)
                {
                    uint pw = Bin.U16(d, o + k * 6) | ((uint)Bin.U16(d, o + k * 6 + 2) << 16);
                    int ts = Bin.U16(d, o + k * 6 + 4);
                    if (pw < 50 || pw > 500000 || ts < 1 || ts > 40) { ok = false; break; }
                }
                if (ok && Bin.U16(d, o) == 1000) return o; // SD Standard power anchor
            }
            return -1;
        }
        static int FindGeneral(byte[] d, int engines)
        {
            for (int o = engines + 66; o <= engines + 68 && o + 13 * 18 <= d.Length; o++)
            {
                // rec 4 = Cargo Module (cargo space 50 at +2); rec 8 = Small Disruption Shield (shielding 200 at +10); rec 9 = Large (400)
                if (Bin.U16(d, o + 4 * 18 + 2) == 50 && Bin.U16(d, o + 8 * 18 + 10) == 200 && Bin.U16(d, o + 9 * 18 + 10) == 400)
                    return o;
            }
            return -1;
        }
        public int ItemRec(int item) { return EquipData + item * 24; }
        public int ItemType(byte[] d, int item) { return d[ItemRec(item)]; }        // 0 engine, 1 weapon, 2 general
        public int ItemDataIdx(byte[] d, int item) { return d[ItemRec(item) + 1]; }
        public int WeaponRec(int w) { return WeaponData + w * 34; }
        public int EngineRec(int e) { return EngineData + e * 6; }
        public int GeneralRec(int g) { return GeneralData + g * 18; }

        public static readonly string[] ItemNames = {
            "Bolter 4000 Laser Gun","Lancer 7000 Laser Gun","Rendor Plasma Gun","Lineage Plasma Cannon","Plasma Multi-System",
            "Light Disruptor Beam","Medium Disruptor Beam","Heavy Disruptor Beam","40mm Auto Cannon","Janitor Missile Array",
            "Justice Missile Launcher","Prophet Missile Array","Retribution Missile Launcher","Disruptor Bomb Launcher","Stasis Bomb Launcher",
            "Disruptor Multi-Bomb Launcher","Laser Defense Array","Plasma Defense Array","SD Standard","SD Deluxe",
            "SD Sports","SD Turbo","SD Elite","SD Special","40mm Auto Cannon Turret","Airguard Anti-Air Cannon",
            "GLM Array","Plasma Turret Cannon","GLM Air defense","Rumble Cannon","Metro Roadhog","Metro Roadgrav",
            "Metro Turbograv","Metro Powergrav","Metro Multipower Plus","Light Weapons Control","Medium Weapons Control","Heavy Weapons Control",
            "Advanced Control System","Cargo Module","Passenger Module","Bio-Transport Module","Missile Evasion Matrix",
            "Small Disruption Shield","Large Disruption Shield","Cloaking Field","Teleporter","Dimension Shifter" };
        public static readonly string[] GeneralFieldNames = {
            "Accuracy modifier", "Cargo space", "Passenger space", "Alien containment space", "Missile jamming",
            "Shielding", "Cloaking", "Teleporting", "Dimension shifting" };
    }

    // ---------------- Savegame bases ----------------
    public class SaveBase
    {
        public int RecOffset;
        public string Name;
        public int BuildingIndex;
        public int GridOffset { get { return RecOffset + 30; } }
    }
    public static class SaveBases
    {
        public static readonly string[] FacilityNames = {
            "Access Lift","Living Quarters","Stores","Cells","Medical Bay","Training Area",
            "Psi-gym","Security Station","Advanced Security Station","Vehicle Repair Bay","Biochemistry Lab","Advanced Biochemistry Lab",
            "Quantum Physics Lab","Advanced Quantum Physics Lab","Alien Containment","Advanced Alien Containment","Workshop","Advanced Workshop" };
        public static readonly string[] FacilityShort = {
            "Lift","Living","Stores","Cells","Medical","Training",
            "Psi","Security","Adv Sec","Repair","Biochem","Adv Bio",
            "Quantum","Adv Quant","Contain","Adv Cont","Workshop","Adv Work" };
        // Facilities that occupy a 2x2 footprint (anchor cell + marker cells
        // 201/203/202): Vehicle Repair Bay, Advanced Biochemistry Lab,
        // Advanced Quantum Physics Lab and Advanced Workshop. Verified
        // against real savegame grids; earlier versions listed only the
        // first two, which corrupted grids when placing/removing the other
        // two. Removal below is marker-driven as a second line of defence.
        public static bool IsTwoByTwo(int fid) { return fid == 9 || fid == 11 || fid == 13 || fid == 17; }

        static bool ValidGridByte(byte b)
        {
            if (b == 0 || b == 201 || b == 202 || b == 203) return true;
            if (b >= 3 && b <= 33) return true;
            return false;
        }
        public static List<SaveBase> Find(byte[] d)
        {
            var found = new List<SaveBase>();
            for (int o = 0; o + 702 <= d.Length; o++)
            {
                if (d[o + 1] != 0) continue;                       // building index < 256
                int idx = Bin.U16(d, o); if (idx > 500) continue;
                string nm = Bin.ReadName(d, o + 2, 22);
                if (nm.Length < 3) continue;
                bool nameOk = true;
                foreach (char c in nm) if (!(char.IsLetterOrDigit(c) || c == ' ')) { nameOk = false; break; }
                if (!nameOk) continue;
                int nz = 0; bool hasLift = false; bool gridOk = true;
                for (int i = 0; i < 64; i++)
                {
                    byte b = d[o + 30 + i];
                    if (!ValidGridByte(b)) { gridOk = false; break; }
                    if (b != 0) nz++;
                    if (b == 16) hasLift = true;
                }
                if (!gridOk || nz < 8 || !hasLift) continue;
                bool tailZero = true;                              // +94..+119 are zero in real base records
                for (int i = 94; i < 120; i++) if (d[o + i] != 0) { tailZero = false; break; }
                if (!tailZero) continue;
                found.Add(new SaveBase { RecOffset = o, Name = nm, BuildingIndex = idx });
                o += 100;                                          // skip past this record's likely span
            }
            return found;
        }
        public static byte Cell(byte[] d, SaveBase b, int x, int y) { return d[b.GridOffset + y * 8 + x]; }
        // Facility occupying a cell: returns facility id 0..17, -1 = empty, -2 = unrecognised code.
        // (ax, ay) receives the facility's anchor (top-left) cell.
        public static int FacilityAt(byte[] d, SaveBase b, int x, int y, out int ax, out int ay)
        {
            ax = x; ay = y;
            byte v = Cell(d, b, x, y);
            if (v == 0) return -1;
            if (v == 201 || v == 202 || v == 203)
            {
                if (v == 201) ax = x - 1;
                if (v == 203) ay = y - 1;
                if (v == 202) { ax = x - 1; ay = y - 1; }
                if (ax < 0 || ay < 0) return -2;
                byte av = Cell(d, b, ax, ay);
                if (av >= 16 && av <= 33) return av - 16;
                return -2;
            }
            if (v >= 16 && v <= 33) return v - 16;
            return -2; // small codes (3..15): seen in real bases, meaning not yet identified - never edited
        }
        public static bool IsCompanion(byte[] d, SaveBase b, int x, int y)
        { byte v = Cell(d, b, x, y); return v == 201 || v == 202 || v == 203; }
        // Remove the facility occupying cell (x,y). Returns false if it must not be touched
        // (access lift, or an unrecognised code).
        public static bool RemoveAt(GameFile f, SaveBase b, int x, int y)
        {
            int ax, ay;
            int fid = FacilityAt(f.Data, b, x, y, out ax, out ay);
            if (fid <= 0) return false; // empty, unknown, or the lift (0)
            // Marker-driven: if the companion cells are present, clear all
            // four, whatever the facility list says - never orphan markers.
            if (ax <= 6 && ay <= 6
                && Cell(f.Data, b, ax + 1, ay) == 201 && Cell(f.Data, b, ax, ay + 1) == 203 && Cell(f.Data, b, ax + 1, ay + 1) == 202)
            {
                for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
                    f.Data[b.GridOffset + (ay + dy) * 8 + (ax + dx)] = 0;
            }
            else f.Data[b.GridOffset + ay * 8 + ax] = 0;
            f.Dirty = true;
            return true;
        }
        // Place a facility with its anchor at (x,y). All covered cells must be empty.
        public static bool Place(GameFile f, SaveBase b, int x, int y, int fid)
        {
            if (fid <= 0 || fid > 17) return false;
            if (IsTwoByTwo(fid))
            {
                if (x > 6 || y > 6) return false;
                for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
                    if (Cell(f.Data, b, x + dx, y + dy) != 0) return false;
                f.Data[b.GridOffset + y * 8 + x] = (byte)(fid + 16);
                f.Data[b.GridOffset + y * 8 + x + 1] = 201;
                f.Data[b.GridOffset + (y + 1) * 8 + x] = 203;
                f.Data[b.GridOffset + (y + 1) * 8 + x + 1] = 202;
            }
            else
            {
                if (Cell(f.Data, b, x, y) != 0) return false;
                f.Data[b.GridOffset + y * 8 + x] = (byte)(fid + 16);
            }
            f.Dirty = true;
            return true;
        }
        // Match the base's occupied-cell pattern against the 16 EXE layouts.
        // Returns the layout index with the fewest mismatches, or -1.
        public static int MatchLayout(byte[] saveData, SaveBase b, byte[] exeData, int layoutTable)
        {
            if (layoutTable < 0) return -1;
            int best = -1, bestScore = int.MaxValue;
            for (int l = 0; l < 16; l++)
            {
                int score = 0;
                for (int i = 0; i < 64; i++)
                {
                    bool occ = saveData[b.GridOffset + i] != 0;
                    bool usable = exeData[layoutTable + l * 64 + i] != 0;
                    if (occ != usable) score++;
                }
                if (score < bestScore) { bestScore = score; best = l; }
            }
            return best;
        }
    }
}
