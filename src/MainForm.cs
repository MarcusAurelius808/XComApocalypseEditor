using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ApocEditor
{
    public class MainForm : Form
    {
        // Loaded state
        GameFile ufoFile, tacFile, saveFile;
        ExeTables ufoTables, tacTables;
        SaveGame save;

        // UI
        TabControl tabs;
        Label statusLabel;
        Button saveAllButton;
        TextBox descBox;

        // Agents tab
        ListBox agentList;
        NumericUpDown[] curStatBoxes, baseStatBoxes;
        ComboBox[] armorBoxes;
        Label agentInfoLabel;
        Label assignLabel;
        Label agentHealthLabel;
        ComboBox assignTypeBox;
        Button assignApplyBtn;

        // Agent Inventory tab
        ComboBox invAgentPicker;
        ComboBox[] invItemBoxes;
        NumericUpDown[] invAmmoBoxes, invTypeBoxes;
        Label[] invCoverLabels;
        Label invInfoLabel;
        bool loadingInventory;

        // Vehicle types tab
        ListBox vehTypeList;
        NumericUpDown[] vehFieldBoxes;

        // Your vehicles tab
        ListBox yourVehList;
        TextBox vehNameBox;
        Label vehTypeLabel;
        CheckBox showAllVehBox;
        List<int> yourVehIndices = new List<int>();
        Label vehModelLabel;
        ComboBox vehModelCombo;
        ComboBox vehTypeCombo;
        List<int> vehModelFrames = new List<int>();

        // Unit types tab
        ListBox unitTypeList;
        NumericUpDown[] typeBaseBoxes, typeIncBoxes;
        Label movementLabel;

        // Layouts tab
        ComboBox layoutPicker;
        Button[,] layoutCells;
        int currentLayout = 0;

        // Your vehicles (savegame) extra editors
        NumericUpDown vehConstBox, vehShieldBox;
        NumericUpDown[] vehArmorBoxes;

        // Weapons & equipment tab (EXE)
        AgentEquipTables ufoEquip, tacEquip;
        ListBox equipList;
        NumericUpDown eqScoreBox, eqWeightBox, eqStoreBox, eqProtBox, eqDmgModBox;
        NumericUpDown eqGenEffBox, eqGenRoundsBox, eqGenRechBox;
        ComboBox[] eqAmmoPayloadBoxes;
        NumericUpDown[] eqAmmoRoundsBoxes, eqAmmoRechBoxes;
        // Rounds/charges values as loaded for the selected item, so an
        // existing >127 value is preserved untouched and only new edits
        // are capped at 127 (signed-byte clip rounds).
        int[] loadedAmmoRounds = new int[3];
        int loadedGenRounds;
        ComboBox eqPayloadPicker;
        NumericUpDown eqWeaponDmgBox;
        string[] payloadNames;
        NumericUpDown[] eqPayloadBoxes; // order matches AgentEquipTables.PayloadFieldNames (accuracy handled separately)
        NumericUpDown eqPayloadAccBox;
        Label equipKindLabel;
        Panel eqArmorPanel, eqWeaponPanel, eqGeneralPanel;
        bool loadingEquip;

        // Vehicle equipment tab (EXE)
        VehicleEquipTables vehEq;
        ListBox vehEqList;
        NumericUpDown veWeightBox, veMaxAmmoBox, veStoreBox;
        NumericUpDown veWepDmgBox, veWepAccBox, veWepDelayBox, veWepRangeBox, veWepSpeedBox, veWepTurnBox, veWepTtlBox, veWepArc1Box, veWepArc2Box, veWepPdBox;
        CheckBox veWepGuidedBox;
        NumericUpDown veEngPowerBox, veEngSpeedBox;
        NumericUpDown[] veGenBoxes;
        Label vehEqKindLabel;
        Panel veWeaponPanel, veEnginePanel, veGeneralPanel;
        bool loadingVehEq;

        // Your bases tab (savegame)
        List<SaveBase> foundBases = new List<SaveBase>();
        ListBox baseList;
        Button[,] baseCells;
        ComboBox baseFacilityBox;
        Label baseInfoLabel;
        Button baseRemoveBtn;
        int selBaseX = -1, selBaseY = -1;

        public MainForm()
        {
            Text = "ApocEditor v14 - X-COM Apocalypse Editor (enhanced Apoc'd-style tool)";
            FormClosing += (s, e) => { if (!ConfirmDiscardUnsaved("close the editor")) e.Cancel = true; };
            Width = 1080; Height = 720;
            MinimumSize = new Size(900, 600);

            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(4) };
            var openFolderBtn = new Button { Text = "Open game folder...", AutoSize = true };
            openFolderBtn.Click += (s, e) => OpenGameFolder();
            var openExeBtn = new Button { Text = "Open UFO2P.EXE...", AutoSize = true };
            openExeBtn.Click += (s, e) => OpenExeDialog();
            var openSaveBtn = new Button { Text = "Open savegame...", AutoSize = true };
            openSaveBtn.Click += (s, e) => OpenSaveDialog();
            saveAllButton = new Button { Text = "Save all changes", AutoSize = true, Enabled = false };
            saveAllButton.Click += (s, e) => SaveAll();
            toolbar.Controls.Add(openFolderBtn);
            toolbar.Controls.Add(openExeBtn);
            toolbar.Controls.Add(openSaveBtn);
            toolbar.Controls.Add(saveAllButton);
            Controls.Add(toolbar);

            statusLabel = new Label { Dock = DockStyle.Bottom, Height = 22, Text = "ApocEditor v14 - Max writes Stamina 200/200, Accuracy 100 (Current) / 4 (Base), everything else 100. Clip rounds are a signed byte in-game: values above 127 wrap negative and the clip becomes unusable, so rounds/charges edits are capped at 127 (existing higher values are shown as-is and left untouched until you edit them). Open a game folder (or the individual files) to begin. Nothing is written until you press 'Save all changes'; every save creates a timestamped backup first." };
            Controls.Add(statusLabel);

            tabs = new TabControl { Dock = DockStyle.Fill };
            Controls.Add(tabs);
            tabs.BringToFront();

            BuildAgentsTab();
            BuildInventoryTab();
            BuildVehicleTypesTab();
            BuildYourVehiclesTab();
            BuildUnitTypesTab();
            BuildEquipTab();
            BuildVehEquipTab();
            BuildLayoutsTab();
            BuildBasesTab();
            BuildHelpTab();
        }

        void SetStatus(string s) { statusLabel.Text = s; }
        bool AnyDirty()
        {
            return (ufoFile != null && ufoFile.Dirty) || (tacFile != null && tacFile.Dirty) || (saveFile != null && saveFile.Dirty);
        }
        // Returns true when it is safe to proceed (nothing unsaved, or the
        // user confirmed discarding). Guards close / open-another-file so
        // edits are never silently lost.
        bool ConfirmDiscardUnsaved(string action)
        {
            if (!AnyDirty()) return true;
            return MessageBox.Show(
                "You have unsaved changes. If you " + action + " now, they will be lost.\n\nContinue anyway?",
                "Unsaved changes", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK;
        }
        void RefreshSaveButton()
        {
            saveAllButton.Enabled = (ufoFile != null && ufoFile.Dirty) || (tacFile != null && tacFile.Dirty) || (saveFile != null && saveFile.Dirty);
        }
        void Describe(string text) { if (descBox != null) descBox.Text = text; }

        // ---------------- file loading ----------------
        void OpenGameFolder()
        {
            if (!ConfirmDiscardUnsaved("open another game folder")) return;
            using (var dlg = new FolderBrowserDialog { Description = "Select the X-COM Apocalypse folder (the one containing UFOEXE / the game files, or a savegame folder)" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string dir = dlg.SelectedPath;
                string ufo = FindFile(dir, "UFO2P.EXE");
                if (ufo != null) LoadExe(ufo);
                else SetStatus("No UFO2P.EXE found in or under " + dir + " - open it manually if it lives elsewhere.");
                string[] saves = Directory.GetFiles(dir, "SAVEGAME.*", SearchOption.AllDirectories);
                if (saves.Length > 0) LoadSave(saves[0]);
            }
        }
        static string FindFile(string dir, string name)
        {
            try
            {
                string[] hits = Directory.GetFiles(dir, name, SearchOption.AllDirectories);
                return hits.Length > 0 ? hits[0] : null;
            }
            catch { return null; }
        }
        void OpenExeDialog()
        {
            if (!ConfirmDiscardUnsaved("open another EXE")) return;
            using (var dlg = new OpenFileDialog { Filter = "UFO2P.EXE|UFO2P.EXE|Executable files|*.EXE|All files|*.*" })
                if (dlg.ShowDialog() == DialogResult.OK) LoadExe(dlg.FileName);
        }
        void OpenSaveDialog()
        {
            if (!ConfirmDiscardUnsaved("open another savegame")) return;
            using (var dlg = new OpenFileDialog { Filter = "Cityscape saves|SAVEGAME.*|All files|*.*" })
                if (dlg.ShowDialog() == DialogResult.OK) LoadSave(dlg.FileName);
        }

        void LoadExe(string path)
        {
            try
            {
                ufoFile = new GameFile(path);
                ufoTables = new ExeTables(ufoFile);
                string msg = "Loaded " + path;
                msg += "\n  Base layouts table: " + (ufoTables.LayoutTable >= 0 ? "found" : "NOT FOUND");
                msg += "\n  Agent types table: " + (ufoTables.AgentTypeTable >= 0 ? "found" : "NOT FOUND");
                msg += "\n  Vehicle types table: " + (ufoTables.VehicleTable >= 0 ? "found" : "NOT FOUND");
                // companion TACP.EXE in the same folder (agent types are mirrored there by the game)
                string tacPath = Path.Combine(Path.GetDirectoryName(path), "TACP.EXE");
                if (File.Exists(tacPath))
                {
                    tacFile = new GameFile(tacPath);
                    tacTables = new ExeTables(tacFile);
                    tacEquip = new AgentEquipTables(tacFile.Data);
                    msg += "\n  TACP.EXE found alongside; its agent-type table: " + (tacTables.AgentTypeTable >= 0 ? "found (will be kept in sync)" : "not found");
                    msg += "\n  TACP.EXE agent equipment tables: " + (tacEquip.Found ? "found (kept in sync)" : "not found");
                }
                else
                {
                    // Never keep a previous game's TACP.EXE paired with this
                    // EXE: synced edits would land in the wrong copy.
                    tacFile = null; tacTables = null; tacEquip = null;
                    msg += "\n  No TACP.EXE alongside this EXE - tactical tables will not be synced.";
                }
                ufoEquip = new AgentEquipTables(ufoFile.Data);
                payloadNames = null;
                vehEq = new VehicleEquipTables(ufoFile.Data);
                msg += "\n  Agent equipment tables (weapons/armour payloads): " + (ufoEquip.Found ? "found" : "NOT FOUND");
                msg += "\n  Vehicle equipment tables: " + (vehEq != null && vehEq.Found ? "found" : "NOT FOUND");
                if (ufoTables.AgentTypeTable < 0 && ufoTables.VehicleTable < 0 && ufoTables.LayoutTable < 0)
                    MessageBox.Show("None of the known data tables were found in this file.\nIt may be a different game build than this editor supports (it was built and verified against the GOG version).\n\n" + msg, "Unrecognised build", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SetStatus(msg.Replace("\n", "  "));
                RefreshVehicleTypeList();
                RefreshUnitTypeList();
                RefreshLayoutGrid();
                RefreshEquipList();
                RefreshVehEqList();
                RefreshYourVehicleList();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Could not load EXE", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void LoadSave(string path)
        {
            try
            {
                saveFile = new GameFile(path);
                save = new SaveGame(saveFile);
                if (!save.Valid)
                {
                    MessageBox.Show("This file does not look like a compatible cityscape savegame:\n" + save.ValidationError, "Save not recognised", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    save = null; saveFile = null; return;
                }
                SetStatus(ufoFile == null
                    ? "Loaded savegame " + path + "  -  NOTE: no UFO2P.EXE is loaded, so the (EXE) tabs are empty. Use 'Open game folder...' on the main game folder (the one containing the UFOEXE folder), or 'Open UFO2P.EXE...' to load it."
                    : "Loaded savegame " + path);
                RefreshAgentList();
                RefreshInventoryPicker();
                RefreshYourVehicleList();
                foundBases = SaveBases.Find(saveFile.Data);
                RefreshBaseList();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Could not load savegame", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void SaveAll()
        {
            // If a file changed on disk since it was loaded (the game saved
            // over it, another editor touched it), overwriting would lose
            // that newer state. Warn first; the backup still protects us.
            foreach (var f in new[] { ufoFile, tacFile, saveFile })
            {
                if (f != null && f.Dirty && f.ChangedOnDisk())
                {
                    if (MessageBox.Show(
                        Path.GetFileName(f.Path) + " has changed on disk since it was loaded " +
                        "(for example, the game saved while the editor was open).\n\n" +
                        "Saving now will overwrite that newer version. The current on-disk " +
                        "version will be kept in the ApocEditorBackups folder.\n\nSave anyway?",
                        "File changed on disk", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                        return;
                    break;
                }
            }
            var saved = new List<string>();
            try
            {
                if (ufoFile != null && ufoFile.Dirty) { ufoFile.SaveWithBackup(); saved.Add(Path.GetFileName(ufoFile.Path)); }
                if (tacFile != null && tacFile.Dirty) { tacFile.SaveWithBackup(); saved.Add(Path.GetFileName(tacFile.Path)); }
                if (saveFile != null && saveFile.Dirty) { saveFile.SaveWithBackup(); saved.Add(Path.GetFileName(saveFile.Path)); }
                SetStatus(saved.Count > 0
                    ? "Saved: " + string.Join(", ", saved) + " (originals backed up in the ApocEditorBackups folder next to each file). Fully quit and restart the game to pick up EXE changes."
                    : "No changes to save.");
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Save failed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshSaveButton();
        }

        // ================= AGENTS TAB =================
        void BuildAgentsTab()
        {
            var page = new TabPage("Agents (savegame)");
            tabs.TabPages.Add(page);

            agentList = new ListBox { Dock = DockStyle.Left, Width = 190 };
            agentList.SelectedIndexChanged += (s, e) => LoadSelectedAgent();
            page.Controls.Add(agentList);

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            page.Controls.Add(right);
            right.BringToFront();

            agentInfoLabel = new Label { Dock = DockStyle.Top, Height = 36, Font = new Font(Font, FontStyle.Bold) };
            right.Controls.Add(agentInfoLabel);

            var assignPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
            assignLabel = new Label { Text = "Assignment:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
            assignPanel.Controls.Add(assignLabel);
            assignTypeBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
            assignTypeBox.Items.AddRange(new object[] { "Building", "Vehicle", "Inactive" });
            assignPanel.Controls.Add(assignTypeBox);
            assignApplyBtn = new Button { Text = "Apply assignment type", AutoSize = true };
            assignApplyBtn.Click += (s, e) => ApplyAssignment();
            assignPanel.Controls.Add(assignApplyBtn);
            assignPanel.Controls.Add(new Label { Text = "Only the type changes - the kept target (base/vehicle) stays as it is. An INACTIVE agent appears in no in-game roster.", AutoSize = true, Padding = new Padding(8, 6, 0, 0) });
            right.Controls.Add(assignPanel);

            var maxPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34 };
            var maxOne = new Button { Text = "Max this agent", AutoSize = true };
            maxOne.Click += (s, e) => MaxAgent(false);
            var maxAll = new Button { Text = "Max ALL agents", AutoSize = true };
            maxAll.Click += (s, e) => MaxAgent(true);
            maxPanel.Controls.Add(maxOne);
            maxPanel.Controls.Add(maxAll);
            maxPanel.Controls.Add(new Label { Text = "Max profile (v13), applied to BOTH stat blocks: TU/Health/Reactions/Strength/Bravery/Psi 100, Stamina 200, Accuracy 100 (Current) / 4 (Base).", AutoSize = true, Padding = new Padding(8, 6, 0, 0) });
            right.Controls.Add(maxPanel);

            var healthPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34 };
            agentHealthLabel = new Label { Text = "Health:", AutoSize = true, Padding = new Padding(0, 6, 8, 0) };
            healthPanel.Controls.Add(agentHealthLabel);
            var healOne = new Button { Text = "Restore health", AutoSize = true };
            healOne.Click += (s, e) => HealSelectedAgent();
            healthPanel.Controls.Add(healOne);
            var healAll = new Button { Text = "Heal ALL injured agents", AutoSize = true };
            healAll.Click += (s, e) => HealAllAgents();
            healthPanel.Controls.Add(healAll);
            healthPanel.Controls.Add(new Label { Text = "Restoring sets both current-health bytes to the agent's full (base) health. Nothing else changes.", AutoSize = true, Padding = new Padding(8, 6, 0, 0) });
            right.Controls.Add(healthPanel);

            var grids = new TableLayoutPanel { Dock = DockStyle.Top, Height = 300, ColumnCount = 2 };
            grids.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grids.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            curStatBoxes = BuildStatGrid(grids, 0, "Current stats (the game reads these)",
                "These are the agent's live stats - the ones shown on the agent sheet and used in combat.");
            baseStatBoxes = BuildStatGrid(grids, 1, "Base / potential stats (second block)",
                "The record's second stat copy. IMPORTANT: this is the ONLY block the original Apoc'd edits in savegames, which is why its changes often don't appear in-game. The Max buttons update BOTH blocks together; typing in a grid changes only that block.");
            // All stat boxes, Accuracy included, show and edit the stored bytes
            // directly - the two blocks store Accuracy differently (Current is
            // the value itself, Base is inverted), which the profile note and
            // the Accuracy description spell out.
            right.Controls.Add(grids);

            var armorGroup = new GroupBox { Text = "Armor (applied to the agent record AND the deployed-unit mirror, like the game does)", Dock = DockStyle.Top, Height = 120 };
            right.Controls.Add(armorGroup);
            string[] pieceNames = { "Legs", "Body", "Left Arm", "Right Arm", "Head" };
            armorBoxes = new ComboBox[5];
            for (int p = 0; p < 5; p++)
            {
                int piece = p;
                var lbl = new Label { Text = pieceNames[p] + ":", Location = new Point(10 + (p % 3) * 250, 22 + (p / 3) * 30), AutoSize = true };
                var cb = new ComboBox { Location = new Point(80 + (p % 3) * 250, 19 + (p / 3) * 30), Width = 165, DropDownStyle = ComboBoxStyle.DropDownList };
                cb.Items.AddRange(new object[] { "None", "Megapol", "Marsec", "X-COM Disruptor" });
                cb.SelectedIndexChanged += (s, e) => ApplyArmorFromBoxes();
                armorGroup.Controls.Add(lbl);
                armorGroup.Controls.Add(cb);
                armorBoxes[p] = cb;
            }
            var xcomBtn = new Button { Text = "Give full X-COM Disruptor set", Location = new Point(10, 82), AutoSize = true };
            xcomBtn.Click += (s, e) => { for (int p = 0; p < 5; p++) armorBoxes[p].SelectedIndex = 3; };
            armorGroup.Controls.Add(xcomBtn);
            var armorNote = new Label { Text = "Note: the Marsec Body piece is the flight unit - swapping it for any other body armor removes that agent's ability to fly.", Location = new Point(190, 86), AutoSize = true };
            armorGroup.Controls.Add(armorNote);

            descBox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Text = "Select an agent, then click any stat to see what it does. Tip: use the Max buttons rather than typing - they update both stat blocks plus the armor mirror records in one go." };
            right.Controls.Add(descBox);
            descBox.BringToFront();
        }

        NumericUpDown[] BuildStatGrid(TableLayoutPanel parent, int col, string title, string help)
        {
            var group = new GroupBox { Text = title, Dock = DockStyle.Fill };
            parent.Controls.Add(group, col, 0);
            var boxes = new NumericUpDown[10];
            for (int i = 0; i < 10; i++)
            {
                int stat = i;
                var lbl = new Label { Text = SaveGame.StatNames[i], Location = new Point(10, 22 + i * 26), Width = 85, AutoSize = false };
                var box = new NumericUpDown { Location = new Point(100, 20 + i * 26), Width = 60, Minimum = 0, Maximum = 255 };
                box.Enter += (s, e) => Describe(SaveGame.StatNames[stat] + " - " + SaveGame.StatDescriptions[stat] + "\r\n\r\n" + help);
                box.ValueChanged += (s, e) => StatBoxChanged(col == 0, stat, (int)box.Value);
                group.Controls.Add(lbl);
                group.Controls.Add(box);
                boxes[i] = box;
            }
            return boxes;
        }

        bool loadingAgent;
        void RefreshAgentList()
        {
            agentList.Items.Clear();
            if (save == null) return;
            for (int i = 0; i < SaveGame.AgentCount; i++)
                if (save.AgentExists(i)) agentList.Items.Add(i + ": " + save.AgentName(i) + (save.IsInjured(i) ? "  [injured]" : ""));
            if (agentList.Items.Count > 0) agentList.SelectedIndex = 0;
        }
        int SelectedAgent()
        {
            if (save == null || agentList.SelectedItem == null) return -1;
            return int.Parse(agentList.SelectedItem.ToString().Split(':')[0]);
        }
        void LoadSelectedAgent()
        {
            int a = SelectedAgent(); if (a < 0) return;
            loadingAgent = true;
            agentInfoLabel.Text = save.AgentName(a) + "   (record #" + a + ")";
            for (int i = 0; i < 10; i++)
            {
                curStatBoxes[i].Value = save.GetCurrentStat(a, i);
                baseStatBoxes[i].Value = save.GetBaseStat(a, i);
            }
            int[] uiToPiece = { 0, 1, 3, 2, 4 };
            for (int p = 0; p < 5; p++)
            {
                int id = save.GetArmorPiece(a, uiToPiece[p]);
                int set, piece; SaveGame.ArmorIdDecode(id, out set, out piece);
                armorBoxes[p].SelectedIndex = id == 0 ? 0 : (set >= 0 ? set + 1 : 0);
            }
            RefreshAssignmentUi(a);
            RefreshHealthUi(a);
            loadingAgent = false;
        }
        void RefreshHealthUi(int a)
        {
            int full = save.GetBaseStat(a, 1);
            int city = save.GetCityHealth(a);
            int snap = save.GetCurrentStat(a, 1);
            bool inj = save.IsInjured(a);
            agentHealthLabel.Text = "Health: " + city + " / " + full + (inj ? "  -  INJURED" : "  -  full health") + (snap != city ? "  (last-mission snapshot: " + snap + ")" : "");
            agentHealthLabel.ForeColor = inj ? Color.Red : Color.Black;
            agentHealthLabel.Font = inj ? new Font(Font, FontStyle.Bold) : Font;
        }
        void HealSelectedAgent()
        {
            if (loadingAgent) return;
            int a = SelectedAgent(); if (a < 0) return;
            if (!save.IsInjured(a)) { SetStatus(save.AgentName(a) + " is already at full health."); return; }
            save.HealAgent(a);
            RefreshSaveButton();
            LoadSelectedAgent();
            SetStatus(save.AgentName(a) + " restored to full health (" + save.GetBaseStat(a, 1) + "). Remember to save.");
        }
        void HealAllAgents()
        {
            if (save == null) return;
            int healed = 0;
            for (int i = 0; i < SaveGame.AgentCount; i++)
                if (save.AgentExists(i) && save.IsInjured(i)) { save.HealAgent(i); healed++; }
            RefreshSaveButton();
            RefreshAgentList();
            SetStatus(healed > 0 ? "Healed " + healed + " injured agent(s) to full health. Remember to save." : "No injured agents found.");
        }
        void RefreshAssignmentUi(int a)
        {
            int type = save.GetAssignmentType(a);
            int target = save.GetAssignmentTarget(a);
            assignLabel.Text = "Assignment: " + save.AssignmentText(a, foundBases);
            assignLabel.ForeColor = type == SaveGame.AssignInactive ? Color.Red : Color.Black;
            assignLabel.Font = type == SaveGame.AssignInactive ? new Font(Font, FontStyle.Bold) : Font;
            if (type == SaveGame.AssignBuilding) assignTypeBox.SelectedIndex = 0;
            else if (type == SaveGame.AssignVehicle) assignTypeBox.SelectedIndex = 1;
            else if (type == SaveGame.AssignInactive)
            {
                // Default the selector to the sensible restore: if the kept target
                // names a real vehicle, restoring as Vehicle is almost certainly
                // the agent's original posting; otherwise Building.
                bool targetIsVehicle = target >= 0 && target < SaveGame.VehicleCount && !string.IsNullOrEmpty(save.VehicleName(target));
                assignTypeBox.SelectedIndex = targetIsVehicle ? 1 : 0;
            }
            else assignTypeBox.SelectedIndex = -1;
        }
        void ApplyAssignment()
        {
            if (loadingAgent) return;
            int a = SelectedAgent(); if (a < 0) return;
            int sel = assignTypeBox.SelectedIndex;
            if (sel < 0) { SetStatus("Pick an assignment type first."); return; }
            int newType = sel == 0 ? SaveGame.AssignBuilding : sel == 1 ? SaveGame.AssignVehicle : SaveGame.AssignInactive;
            int target = save.GetAssignmentTarget(a);
            if (newType == SaveGame.AssignVehicle && (target < 0 || target >= SaveGame.VehicleCount || string.IsNullOrEmpty(save.VehicleName(target))))
            {
                if (MessageBox.Show("This agent's kept target (#" + target + ") does not look like one of your vehicles. Set the type to Vehicle anyway?",
                    "Check target", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            }
            if (newType == SaveGame.AssignInactive && save.GetAssignmentType(a) != SaveGame.AssignInactive)
            {
                if (MessageBox.Show("Setting an agent Inactive removes them from every in-game roster (their target is kept, so it can be undone). Continue?",
                    "Set inactive", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            }
            save.SetAssignmentType(a, newType);
            RefreshAssignmentUi(a);
            RefreshSaveButton();
            SetStatus(save.AgentName(a) + " assignment set to " + save.AssignmentText(a, foundBases) + ". Remember to save.");
        }
        void StatBoxChanged(bool current, int stat, int value)
        {
            if (loadingAgent) return;
            int a = SelectedAgent(); if (a < 0) return;
            if (current) save.SetCurrentStat(a, stat, value); else save.SetBaseStat(a, stat, value);
            RefreshSaveButton();
        }
        void MaxAgent(bool all)
        {
            if (save == null) return;
            var targets = new List<int>();
            if (all) { for (int i = 0; i < SaveGame.AgentCount; i++) if (save.AgentExists(i)) targets.Add(i); }
            else { int a = SelectedAgent(); if (a < 0) return; targets.Add(a); }
            if (!all || MessageBox.Show("Apply the max profile (Stamina 200, Accuracy 100 Current / 4 Base, everything else 100 - both blocks) to all " + targets.Count + " agents?", "Max all agents", MessageBoxButtons.OKCancel) == DialogResult.OK)
            {
                foreach (int a in targets) save.ApplyMax(a);
                LoadSelectedAgent();
                RefreshSaveButton();
                SetStatus("Maxed " + targets.Count + " agent(s) with the max profile. Remember to save.");
            }
        }
        void ApplyArmorFromBoxes()
        {
            if (loadingAgent) return;
            int a = SelectedAgent(); if (a < 0) return;
            int[] uiToPiece = { 0, 1, 3, 2, 4 }; // UI: Legs, Body, Left, Right, Head -> piece idx (0 Legs, 1 Body, 2 Right, 3 Left, 4 Head)
            var ids = new int[5];
            for (int p = 0; p < 5; p++)
            {
                int sel = armorBoxes[p].SelectedIndex; // 0 None, 1 Megapol, 2 Marsec, 3 X-COM
                int piece = uiToPiece[p];
                ids[piece] = sel <= 0 ? 0 : SaveGame.ArmorId(sel - 1, piece);
            }
            save.SetArmor(a, ids);
            RefreshSaveButton();
        }

        // ================= VEHICLE TYPES TAB (EXE - the ship modifier) =================
        // ---------------- Agent Inventory tab ----------------
        // Aligned with the Agents tab: pick an agent (the picker follows the
        // Agents tab selection and vice versa) and edit what they carry,
        // slot by slot - the editor's counterpart to Apoc'd's Agent
        // Inventories screen, except keyed by agent instead of record number.
        void BuildInventoryTab()
        {
            var page = new TabPage("Agent Inventory (savegame)");
            tabs.TabPages.Add(page);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(8, 6, 0, 0) };
            top.Controls.Add(new Label { Text = "Agent:", AutoSize = true, Padding = new Padding(0, 4, 0, 0) });
            invAgentPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
            invAgentPicker.SelectedIndexChanged += (s, e) => { if (!loadingInventory) SyncAgentListToInventory(); };
            top.Controls.Add(invAgentPicker);
            invInfoLabel = new Label { AutoSize = true, Padding = new Padding(10, 4, 0, 0), Font = new Font(Font, FontStyle.Bold) };
            top.Controls.Add(invInfoLabel);
            page.Controls.Add(top);

            var note = new Label { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8, 2, 8, 0),
                Text = "What the selected agent carries, slot by slot. Change an item with its dropdown. Backpack items can cover several cells (a Medi-kit or a Disruptor Shield covers 2x2): covered cells are marked and cannot be edited directly - change or remove the item that covers them. 'Ammo' is the rounds/charge stored with the item (a full Lawpistol Clip reads 16; a Laser Pod reads its charge) - if you swap a weapon or clip, set its Ammo to match. Changes are written when you press 'Save all changes'." };
            page.Controls.Add(note);
            note.BringToFront();
            top.BringToFront();

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8) };
            page.Controls.Add(scroll);
            scroll.BringToFront();

            invItemBoxes = new ComboBox[SaveGame.SlotCount];
            invAmmoBoxes = new NumericUpDown[SaveGame.SlotCount];
            invTypeBoxes = new NumericUpDown[SaveGame.SlotCount];
            invCoverLabels = new Label[SaveGame.SlotCount];
            int y = 6;
            for (int sIdx = 0; sIdx < SaveGame.SlotCount; sIdx++)
            {
                if (sIdx == 0 || sIdx == SaveGame.BackpackFirstSlot)
                {
                    var hdr = new Label { Text = sIdx == 0 ? "Hands, legs, belts, shoulders" : "Back pack (4 x 5 grid)", Location = new Point(8, y), AutoSize = true, Font = new Font(Font, FontStyle.Bold) };
                    scroll.Controls.Add(hdr);
                    y += 24;
                }
                int slot = sIdx;
                var lbl = new Label { Text = SaveGame.SlotNames[slot], Location = new Point(14, y + 3), Width = 105, AutoSize = false };
                scroll.Controls.Add(lbl);
                var cb = new ComboBox { Location = new Point(122, y), Width = 235, DropDownStyle = ComboBoxStyle.DropDownList };
                cb.Items.AddRange(AgentEquipTables.ItemNames);
                cb.SelectedIndexChanged += (s, e) => InventoryItemChanged(slot);
                scroll.Controls.Add(cb);
                invItemBoxes[slot] = cb;
                var cover = new Label { Text = "(covered)", Location = new Point(122, y + 3), Width = 235, AutoSize = false, ForeColor = Color.Gray };
                cover.Visible = false;
                scroll.Controls.Add(cover);
                invCoverLabels[slot] = cover;
                scroll.Controls.Add(new Label { Text = "Ammo:", Location = new Point(368, y + 3), AutoSize = true });
                var ammo = new NumericUpDown { Location = new Point(408, y), Width = 55, Minimum = 0, Maximum = 255 };
                ammo.ValueChanged += (s, e) =>
                {
                    if (loadingInventory) return;
                    int a = InventoryAgent(); if (a < 0) return;
                    int v = (int)ammo.Value;
                    if (v > 127)
                    {
                        // Clip rounds are a signed byte in-game. Existing
                        // higher values display as-is; only edits are capped.
                        v = 127;
                        loadingInventory = true; ammo.Value = 127; loadingInventory = false;
                        SetStatus("Ammo capped at 127 - clip rounds are a signed byte in-game; higher values wrap negative and the clip becomes unusable.");
                    }
                    save.SetSlotAmmo(a, slot, v);
                    RefreshSaveButton();
                };
                scroll.Controls.Add(ammo);
                invAmmoBoxes[slot] = ammo;
                scroll.Controls.Add(new Label { Text = "Wpn type:", Location = new Point(472, y + 3), AutoSize = true });
                var wtype = new NumericUpDown { Location = new Point(530, y), Width = 55, Minimum = 0, Maximum = 255 };
                wtype.ValueChanged += (s, e) => { if (!loadingInventory) { int a = InventoryAgent(); if (a >= 0) { save.SetSlotWeaponType(a, slot, (int)wtype.Value); RefreshSaveButton(); } } };
                scroll.Controls.Add(wtype);
                invTypeBoxes[slot] = wtype;
                y += 26;
            }
            // Follow the Agents tab: when the agent changes there, follow here.
            agentList.SelectedIndexChanged += (s, e) => { if (!loadingInventory) FollowAgentsTab(); };
        }

        int InventoryAgent()
        {
            if (save == null || invAgentPicker == null || invAgentPicker.SelectedItem == null) return -1;
            return int.Parse(invAgentPicker.SelectedItem.ToString().Split(':')[0]);
        }
        // Agents tab selection changed: move the inventory picker to the
        // same agent, then reload. (LoadInventory alone preferred the
        // picker's old agent, so the tabs silently disagreed.)
        void FollowAgentsTab()
        {
            int a = SelectedAgent(); if (a < 0) return;
            loadingInventory = true;
            for (int i = 0; i < invAgentPicker.Items.Count; i++)
                if (invAgentPicker.Items[i].ToString().StartsWith(a + ":")) { invAgentPicker.SelectedIndex = i; break; }
            loadingInventory = false;
            LoadInventory();
        }
        void SyncAgentListToInventory()
        {
            int a = InventoryAgent(); if (a < 0) return;
            loadingInventory = true;
            for (int i = 0; i < agentList.Items.Count; i++)
                if (agentList.Items[i].ToString().StartsWith(a + ":")) { agentList.SelectedIndex = i; break; }
            loadingInventory = false;
            LoadInventory();
        }
        void RefreshInventoryPicker()
        {
            if (invAgentPicker == null) return;
            loadingInventory = true;
            invAgentPicker.Items.Clear();
            if (save != null)
                for (int i = 0; i < SaveGame.AgentCount; i++)
                    if (save.AgentExists(i)) invAgentPicker.Items.Add(i + ": " + save.AgentName(i));
            loadingInventory = false;
            if (invAgentPicker.Items.Count > 0) invAgentPicker.SelectedIndex = 0;
            LoadInventory();
        }
        (int, int) InventoryItemSize(int item)
        {
            var eq = (ufoEquip != null && ufoEquip.Found) ? ufoEquip : tacEquip;
            if (eq == null || !eq.Found) return (1, 1);
            var d = eq == ufoEquip ? ufoFile.Data : tacFile.Data;
            return (eq.ItemWidth(d, item), eq.ItemHeight(d, item));
        }
        void LoadInventory()
        {
            if (invItemBoxes == null || save == null) return;
            int a = InventoryAgent();
            if (a < 0) a = SelectedAgent();
            if (a < 0) return;
            // keep the picker on the same agent as the Agents tab
            if (invAgentPicker.SelectedItem == null || InventoryAgent() != a)
            {
                loadingInventory = true;
                for (int i = 0; i < invAgentPicker.Items.Count; i++)
                    if (invAgentPicker.Items[i].ToString().StartsWith(a + ":")) { invAgentPicker.SelectedIndex = i; break; }
                loadingInventory = false;
            }
            loadingInventory = true;
            int rec = save.InventoryRecordOf(a);
            if (rec < 0)
            {
                invInfoLabel.Text = save.AgentName(a) + " - no inventory record (this agent has never been deployed, so the game has not created one).";
                for (int sIdx = 0; sIdx < SaveGame.SlotCount; sIdx++)
                {
                    invItemBoxes[sIdx].Enabled = false;
                    invAmmoBoxes[sIdx].Enabled = false;
                    invTypeBoxes[sIdx].Enabled = false;
                    invCoverLabels[sIdx].Visible = false;
                }
            }
            else
            {
                invInfoLabel.Text = save.AgentName(a) + " - inventory record #" + (rec + 1);
                for (int sIdx = 0; sIdx < SaveGame.SlotCount; sIdx++)
                {
                    int raw = save.GetSlotItemRaw(a, sIdx);
                    bool covered = raw == 255;
                    invCoverLabels[sIdx].Visible = covered;
                    invItemBoxes[sIdx].Visible = !covered;
                    invItemBoxes[sIdx].Enabled = !covered;
                    invAmmoBoxes[sIdx].Enabled = !covered;
                    invTypeBoxes[sIdx].Enabled = !covered;
                    if (!covered) invItemBoxes[sIdx].SelectedIndex = raw;
                    invAmmoBoxes[sIdx].Value = save.GetSlotAmmo(a, sIdx);
                    invTypeBoxes[sIdx].Value = save.GetSlotWeaponType(a, sIdx);
                }
            }
            loadingInventory = false;
        }
        void InventoryItemChanged(int slot)
        {
            if (loadingInventory || save == null) return;
            int a = InventoryAgent(); if (a < 0) return;
            int item = invItemBoxes[slot].SelectedIndex;
            bool ok = save.SetSlotItem(a, slot, item, InventoryItemSize);
            if (!ok)
                SetStatus("That item does not fit there - its backpack footprint would overlap another item or leave the grid. The slot was left unchanged.");
            RefreshSaveButton();
            LoadInventory(); // refresh footprints / covered cells either way
        }

        void BuildVehicleTypesTab()
        {
            var page = new TabPage("Ships - Vehicle Types (EXE)");
            tabs.TabPages.Add(page);
            vehTypeList = new ListBox { Dock = DockStyle.Left, Width = 200 };
            vehTypeList.SelectedIndexChanged += (s, e) => LoadSelectedVehicleType();
            page.Controls.Add(vehTypeList);

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            page.Controls.Add(right); right.BringToFront();
            right.Controls.Add(new Label { Dock = DockStyle.Top, Height = 30,
                Text = "These are the per-TYPE ship stats stored in UFO2P.EXE: every craft of that type uses them. Fully quit and restart the game after saving." });

            var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 460, ColumnCount = 2 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            var fieldsPanel = new Panel { Dock = DockStyle.Fill };
            grid.Controls.Add(fieldsPanel, 0, 0);
            var vdesc = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Text = "Select a ship, then click a field to see what it does.\r\n\r\nThe big survivability lever is Constitution (hull) plus the six Armour facings. Passenger capacity lets one craft carry a bigger squad." };
            grid.Controls.Add(vdesc, 1, 0);
            right.Controls.Add(grid);

            vehFieldBoxes = new NumericUpDown[VehicleFields.All.Length];
            for (int i = 0; i < VehicleFields.All.Length; i++)
            {
                int f = i;
                var lbl = new Label { Text = VehicleFields.All[i].Name, Location = new Point(0, 4 + i * 26), Width = 150 };
                var box = new NumericUpDown { Location = new Point(155, 2 + i * 26), Width = 80, Minimum = 0, Maximum = 65535 };
                box.Enter += (s, e) => { vdesc.Text = VehicleFields.All[f].Name + " - " + VehicleFields.All[f].Desc; };
                box.ValueChanged += (s, e) => VehicleFieldChanged(f, (int)box.Value);
                fieldsPanel.Controls.Add(lbl);
                fieldsPanel.Controls.Add(box);
                vehFieldBoxes[i] = box;
            }
        }
        void RefreshVehicleTypeList()
        {
            vehTypeList.Items.Clear();
            bool haveTable = ufoTables != null && ufoTables.VehicleTable >= 0;
            if (vehFieldBoxes != null) foreach (var b in vehFieldBoxes) b.Enabled = haveTable;
            if (!haveTable) { vehTypeList.Items.Add("(no UFO2P.EXE loaded)"); return; }
            foreach (string n in ExeTables.VehicleNames) vehTypeList.Items.Add(n);
            if (vehTypeList.Items.Count > 0) vehTypeList.SelectedIndex = 0;
        }
        bool loadingVeh;
        void LoadSelectedVehicleType()
        {
            if (ufoTables == null || ufoTables.VehicleTable < 0 || vehTypeList.SelectedItem == null) return;
            int t = vehTypeList.SelectedIndex;
            loadingVeh = true;
            for (int i = 0; i < VehicleFields.All.Length; i++)
                vehFieldBoxes[i].Value = Bin.U16(ufoFile.Data, ufoTables.VehicleTable + t * 126 + VehicleFields.All[i].Offset);
            loadingVeh = false;
        }
        void VehicleFieldChanged(int field, int value)
        {
            // VehicleTable < 0 means no table was found; the list shows a
            // placeholder row. Writing then would scribble near offset 0.
            if (loadingVeh || ufoTables == null || ufoTables.VehicleTable < 0 || vehTypeList.SelectedItem == null) return;
            int t = vehTypeList.SelectedIndex;
            Bin.PutU16(ufoFile.Data, ufoTables.VehicleTable + t * 126 + VehicleFields.All[field].Offset, value);
            ufoFile.Dirty = true;
            RefreshSaveButton();
        }

        // ================= YOUR VEHICLES TAB (savegame) =================
        void BuildYourVehiclesTab()
        {
            var page = new TabPage("Ships - Your Vehicles (savegame)");
            tabs.TabPages.Add(page);
            yourVehList = new ListBox { Dock = DockStyle.Left, Width = 230 };
            yourVehList.SelectedIndexChanged += (s, e) => LoadSelectedYourVehicle();
            page.Controls.Add(yourVehList);

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            page.Controls.Add(right); right.BringToFront();
            showAllVehBox = new CheckBox { Text = "Show all organisations' vehicles (default: only X-COM's)", Dock = DockStyle.Top, AutoSize = true };
            showAllVehBox.CheckedChanged += (s, e) => RefreshYourVehicleList();
            right.Controls.Add(showAllVehBox);
            vehTypeLabel = new Label { Dock = DockStyle.Top, Height = 24, Font = new Font(Font, FontStyle.Bold) };
            right.Controls.Add(vehTypeLabel);
            var namePanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34 };
            namePanel.Controls.Add(new Label { Text = "Name:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
            vehNameBox = new TextBox { Width = 220 };
            vehNameBox.TextChanged += (s, e) => RenameSelectedVehicle();
            namePanel.Controls.Add(vehNameBox);
            right.Controls.Add(namePanel);
            var statsPanel = new TableLayoutPanel { Dock = DockStyle.Top, Height = 150, ColumnCount = 4, Padding = new Padding(0, 4, 0, 0) };
            statsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            statsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            statsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            statsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            right.Controls.Add(statsPanel);
            vehConstBox = VehStatBox(statsPanel, "Hull (current)", 0, 0);
            vehArmorBoxes = new NumericUpDown[6];
            string[] facingLabels = { "Armour - Rear", "Armour - Top", "Armour - Right", "Armour - Left", "Armour - Bottom", "Armour - Front" };
            vehArmorBoxes[0] = VehStatBox(statsPanel, facingLabels[0], 2, 0);
            vehArmorBoxes[1] = VehStatBox(statsPanel, facingLabels[1], 0, 1);
            vehArmorBoxes[2] = VehStatBox(statsPanel, facingLabels[2], 2, 1);
            vehArmorBoxes[3] = VehStatBox(statsPanel, facingLabels[3], 0, 2);
            vehArmorBoxes[4] = VehStatBox(statsPanel, facingLabels[4], 2, 2);
            vehArmorBoxes[5] = VehStatBox(statsPanel, facingLabels[5], 0, 3);
            vehShieldBox = VehStatBox(statsPanel, "Shield (suspected)", 2, 3);
            var modelPanel = new Panel { Dock = DockStyle.Top, Height = 64, Padding = new Padding(0, 6, 0, 0) };
            vehModelLabel = new Label { Dock = DockStyle.Top, Height = 20, Text = "Cityscape model: (select a vehicle)" };
            modelPanel.Controls.Add(vehModelLabel);
            var modelRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34 };
            modelRow.Controls.Add(new Label { Text = "Model image:", AutoSize = true, Padding = new Padding(0, 6, 6, 0) });
            vehModelCombo = new ComboBox { Width = 320, DropDownStyle = ComboBoxStyle.DropDownList };
            modelRow.Controls.Add(vehModelCombo);
            var setModelBtn = new Button { Text = "Set model", Width = 90 };
            setModelBtn.Click += (s, e) => SetSelectedVehicleModel();
            modelRow.Controls.Add(setModelBtn);
            var alignModelBtn = new Button { Text = "Align model to ship type", Width = 180 };
            alignModelBtn.Click += (s, e) => AlignSelectedVehicleModel();
            modelRow.Controls.Add(alignModelBtn);
            modelPanel.Controls.Add(modelRow);
            right.Controls.Add(modelPanel);
            var typePanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
            typePanel.Controls.Add(new Label { Text = "Ship type:", AutoSize = true, Padding = new Padding(0, 6, 6, 0) });
            vehTypeCombo = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
            vehTypeCombo.Items.AddRange(ExeTables.VehicleNames);
            typePanel.Controls.Add(vehTypeCombo);
            var changeTypeBtn = new Button { Text = "Change ship type", Width = 130 };
            changeTypeBtn.Click += (s, e) => ChangeSelectedVehicleType();
            typePanel.Controls.Add(changeTypeBtn);
            typePanel.Controls.Add(new Label { Text = "Converts this craft to another type (the Apoc'd trick). The model image follows the new type automatically.", AutoSize = true, Padding = new Padding(8, 6, 0, 0) });
            right.Controls.Add(typePanel);
            right.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                Text = "Rename any of your craft here (the name is stored in the savegame, max ~21 characters).\r\n\r\nThis tab also edits THIS individual craft's state, stored in the savegame: its current hull (constitution), its six armour facing values, and a shield value. Armour starts as a copy of the ship type's armour but is stored per craft - your front-line craft already carry 100 per facing here, which is how we know the game honours per-craft values. The 'Shield' field is suspected to be shield charge/strength (it is 100 on your shield-era front-line craft, 0 on most others, and rose 0 -> 100 during a day's operations); treat it as unconfirmed until you've seen it in-game.\r\n\r\nTo change a ship TYPE's base performance (the values new craft of that type start with, plus speed and capacity), use the 'Ships - Vehicle Types (EXE)' tab. Weapon, engine and shield EQUIPMENT stats live in 'Vehicle Equipment (EXE)'.\r\n\r\nMODEL IMAGE: every craft's savegame record stores the frame number of the model it is DRAWN with in the cityscape, copied from its ship type when the craft was created. The game draws the stored copy, not the type - so a craft whose TYPE was changed later (for example a Hawk Air Warrior converted into an Annihilator) keeps flying around with the old model's image. The model line above shows the model each selected craft will actually appear as, flags it in red when it does not match the craft's type, and the list tags such craft '[model mismatch]'. 'Align model to ship type' is the one-click fix: it points the stored model at the type's own model. Or pick any of the 33 models in the dropdown and press 'Set model' to give a craft a different look on purpose. Each type's own model frame is also shown (and editable, carefully) as 'Model image (frame base)' on the 'Ships - Vehicle Types (EXE)' tab.\r\n\r\nCHANGING SHIP TYPE: 'Change ship type' converts the selected craft to any of the 33 types - this is the Apoc'd trick that turned Hawks into Annihilators. The stored model image is aligned to the new type automatically, so the converted craft looks right (the step the old conversion missed). Hull and armour stay as they are (edit them above); the new type's base performance comes from its EXE type record. Fitted weapons and engines keep the old type's layout - check them in-game after a conversion." });
        }
        NumericUpDown VehStatBox(TableLayoutPanel panel, string label, int col, int row)
        {
            panel.Controls.Add(new Label { Text = label, Anchor = AnchorStyles.Left, AutoSize = true }, col, row);
            var b = new NumericUpDown { Minimum = 0, Maximum = 65535, Width = 80 };
            b.ValueChanged += (s, e) => YourVehicleStatChanged();
            panel.Controls.Add(b, col + 1, row);
            return b;
        }
        void YourVehicleStatChanged()
        {
            if (loadingYourVeh || save == null || yourVehList.SelectedItem == null) return;
            int i = yourVehIndices[yourVehList.SelectedIndex];
            save.SetVehicleConstitution(i, (int)vehConstBox.Value);
            for (int f = 0; f < 6; f++) if (vehArmorBoxes[f] != null) save.SetVehicleArmor(i, f, (int)vehArmorBoxes[f].Value);
            if (vehShieldBox != null) save.SetVehicleShield(i, (int)vehShieldBox.Value);
            RefreshSaveButton();
        }
        void RefreshYourVehicleList()
        {
            yourVehList.Items.Clear();
            yourVehIndices.Clear();
            if (save == null) return;
            for (int i = 0; i < SaveGame.VehicleCount; i++)
            {
                if (!showAllVehBox.Checked && save.VehicleOwner(i) != 0) continue;
                string nm = save.VehicleName(i);
                if (nm.Length == 0) continue;
                yourVehIndices.Add(i);
                string tag = "";
                if (ufoTables != null && ufoTables.VehicleTable >= 0 && save.GetVehicleGraphic(i) != ufoTables.VehicleFrameBase(save.VehicleType(i))) tag = "  [model mismatch]";
                yourVehList.Items.Add(nm + "  (" + ExeTables.VehicleNames[save.VehicleType(i)] + ")" + tag);
            }
            if (yourVehList.Items.Count > 0) yourVehList.SelectedIndex = 0;
        }
        bool loadingYourVeh;
        void LoadSelectedYourVehicle()
        {
            if (save == null || yourVehList.SelectedItem == null) return;
            int i = yourVehIndices[yourVehList.SelectedIndex];
            loadingYourVeh = true;
            vehNameBox.Text = save.VehicleName(i);
            vehTypeLabel.Text = ExeTables.VehicleNames[save.VehicleType(i)] + "   (owner organisation index: " + save.VehicleOwner(i) + ", 0 = X-COM)";
            if (vehTypeCombo != null) vehTypeCombo.SelectedIndex = save.VehicleType(i);
            if (vehConstBox != null)
            {
                vehConstBox.Value = save.GetVehicleConstitution(i);
                for (int f = 0; f < 6; f++) vehArmorBoxes[f].Value = save.GetVehicleArmor(i, f);
                vehShieldBox.Value = save.GetVehicleShield(i);
            }
            RefreshVehModelControls(i);
            loadingYourVeh = false;
        }
        void RenameSelectedVehicle()
        {
            if (loadingYourVeh || save == null || yourVehList.SelectedItem == null) return;
            int i = yourVehIndices[yourVehList.SelectedIndex];
            save.RenameVehicle(i, vehNameBox.Text);
            RefreshSaveButton();
        }
        void FillVehModelCombo()
        {
            vehModelCombo.Items.Clear(); vehModelFrames.Clear();
            if (ufoTables == null || ufoTables.VehicleTable < 0) return;
            for (int t = 0; t < 33; t++)
            {
                int fb = ufoTables.VehicleFrameBase(t);
                vehModelFrames.Add(fb);
                vehModelCombo.Items.Add(ExeTables.VehicleNames[t] + "  (frame " + fb + ")");
            }
        }
        void RefreshVehModelControls(int i)
        {
            if (vehModelLabel == null || save == null) return;
            int stored = save.GetVehicleGraphic(i);
            int type = save.VehicleType(i);
            if (ufoTables == null || ufoTables.VehicleTable < 0)
            {
                vehModelLabel.Text = "Cityscape model: stored frame " + stored + " (load UFO2P.EXE to see model names)";
                vehModelLabel.ForeColor = Color.Black;
                return;
            }
            if (vehModelCombo.Items.Count == 0) FillVehModelCombo();
            int modelType = ufoTables.ModelTypeForFrameBase(stored, ufoTables.VehicleMovement(type));
            string modelName = modelType >= 0 ? ExeTables.VehicleNames[modelType] : "unknown model";
            int typeBase = ufoTables.VehicleFrameBase(type);
            int sel = modelType >= 0 ? modelType : vehModelFrames.IndexOf(stored);
            if (sel >= 0 && sel < vehModelCombo.Items.Count) vehModelCombo.SelectedIndex = sel;
            if (stored != typeBase)
            {
                vehModelLabel.Text = "Cityscape model: " + modelName + " (frame " + stored + ")  -  DOES NOT MATCH its type (" + ExeTables.VehicleNames[type] + ", frame " + typeBase + "). The game draws the stored model.";
                vehModelLabel.ForeColor = Color.Red;
            }
            else
            {
                vehModelLabel.Text = "Cityscape model: " + modelName + " (frame " + stored + ")  -  matches its ship type.";
                vehModelLabel.ForeColor = Color.Black;
            }
        }
        void SetSelectedVehicleModel()
        {
            if (save == null || yourVehList.SelectedItem == null || vehModelCombo == null || vehModelCombo.SelectedIndex < 0) return;
            int i = yourVehIndices[yourVehList.SelectedIndex];
            save.SetVehicleGraphic(i, vehModelFrames[vehModelCombo.SelectedIndex]);
            RefreshSaveButton();
            RefreshVehModelControls(i);
            statusLabel.Text = "Model image for '" + save.VehicleName(i) + "' set to " + vehModelCombo.SelectedItem + ". Remember to save.";
        }
        void ChangeSelectedVehicleType()
        {
            if (save == null || yourVehList.SelectedItem == null || vehTypeCombo == null || vehTypeCombo.SelectedIndex < 0) return;
            int i = yourVehIndices[yourVehList.SelectedIndex];
            int nt = vehTypeCombo.SelectedIndex;
            int ot = save.VehicleType(i);
            if (nt == ot) { SetStatus(save.VehicleName(i) + " is already a " + ExeTables.VehicleNames[nt] + "."); return; }
            save.SetVehicleType(i, nt);
            string note = "";
            if (ufoTables != null && ufoTables.VehicleTable >= 0)
            {
                save.SetVehicleGraphic(i, ufoTables.VehicleFrameBase(nt));
                note = " Model image aligned to the " + ExeTables.VehicleNames[nt] + " model.";
            }
            RefreshSaveButton();
            RefreshYourVehicleList();
            int pos = yourVehIndices.IndexOf(i);
            if (pos >= 0) yourVehList.SelectedIndex = pos;
            SetStatus(save.VehicleName(i) + " converted: " + ExeTables.VehicleNames[ot] + " -> " + ExeTables.VehicleNames[nt] + "." + note + " Check its fitted weapons/engines in-game - they were laid out for the old type. Remember to save.");
        }
        void AlignSelectedVehicleModel()
        {
            if (save == null || yourVehList.SelectedItem == null || ufoTables == null || ufoTables.VehicleTable < 0) return;
            int i = yourVehIndices[yourVehList.SelectedIndex];
            int typeBase = ufoTables.VehicleFrameBase(save.VehicleType(i));
            save.SetVehicleGraphic(i, typeBase);
            RefreshSaveButton();
            RefreshVehModelControls(i);
            statusLabel.Text = "Model image for '" + save.VehicleName(i) + "' aligned to its type (" + ExeTables.VehicleNames[save.VehicleType(i)] + ", frame " + typeBase + "). Remember to save.";
        }

        // ================= UNIT TYPES TAB (EXE) =================
        void BuildUnitTypesTab()
        {
            var page = new TabPage("Unit Types (EXE)");
            tabs.TabPages.Add(page);
            unitTypeList = new ListBox { Dock = DockStyle.Left, Width = 200 };
            unitTypeList.SelectedIndexChanged += (s, e) => LoadSelectedUnitType();
            page.Controls.Add(unitTypeList);

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            page.Controls.Add(right); right.BringToFront();
            right.Controls.Add(new Label { Dock = DockStyle.Top, Height = 44,
                Text = "Starting stat generation for every unit type, from UFO2P.EXE (kept in sync with TACP.EXE on save, like the game does).\r\nEach stat is rolled as:  base + random(0 .. increase)  when a new unit is created. This affects NEWLY created units - existing agents keep their stats (edit those in the Agents tab)." });

            var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 430, ColumnCount = 2 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            var fieldsPanel = new Panel { Dock = DockStyle.Fill };
            grid.Controls.Add(fieldsPanel, 0, 0);
            var tdesc = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Text = "Select a unit type, then click a field to see what the stat does.\r\n\r\nThis is the table Apoc'd calls 'Unit Stats'. Note your current UFO2P.EXE already has 'X-COM Agent' combat bases set to 100 - that's a previous edit, visible here." };
            grid.Controls.Add(tdesc, 1, 0);
            right.Controls.Add(grid);

            fieldsPanel.Controls.Add(new Label { Text = "", Location = new Point(0, 2), Width = 150 });
            fieldsPanel.Controls.Add(new Label { Text = "Base", Location = new Point(155, 2), Width = 60 });
            fieldsPanel.Controls.Add(new Label { Text = "+ Increase", Location = new Point(225, 2), Width = 70 });
            typeBaseBoxes = new NumericUpDown[TypeStatFields.All.Length];
            typeIncBoxes = new NumericUpDown[TypeStatFields.All.Length];
            for (int i = 0; i < TypeStatFields.All.Length; i++)
            {
                int f = i;
                var fld = TypeStatFields.All[i];
                var lbl = new Label { Text = fld.Name, Location = new Point(0, 28 + i * 26), Width = 150 };
                var b1 = new NumericUpDown { Location = new Point(155, 26 + i * 26), Width = 60, Minimum = 0, Maximum = fld.IsU16 ? 65535 : 255 };
                var b2 = new NumericUpDown { Location = new Point(225, 26 + i * 26), Width = 60, Minimum = 0, Maximum = fld.IsU16 ? 65535 : 255 };
                b1.Enter += (s, e) => { tdesc.Text = fld.Name + " - " + fld.Desc; };
                b2.Enter += (s, e) => { tdesc.Text = fld.Name + " - " + fld.Desc; };
                b1.ValueChanged += (s, e) => TypeStatChanged(f, true, (int)b1.Value);
                b2.ValueChanged += (s, e) => TypeStatChanged(f, false, (int)b2.Value);
                fieldsPanel.Controls.Add(lbl);
                fieldsPanel.Controls.Add(b1);
                fieldsPanel.Controls.Add(b2);
                typeBaseBoxes[i] = b1; typeIncBoxes[i] = b2;
            }
            movementLabel = new Label { Dock = DockStyle.Top, Height = 22 };
            right.Controls.Add(movementLabel);
        }
        void RefreshUnitTypeList()
        {
            unitTypeList.Items.Clear();
            if (ufoTables == null || ufoTables.AgentTypeTable < 0) { unitTypeList.Items.Add("(no UFO2P.EXE loaded)"); return; }
            foreach (string n in ExeTables.AgentTypeNames) unitTypeList.Items.Add(n);
            if (unitTypeList.Items.Count > 0) unitTypeList.SelectedIndex = 0;
        }
        bool loadingType;
        void LoadSelectedUnitType()
        {
            if (ufoTables == null || ufoTables.AgentTypeTable < 0 || unitTypeList.SelectedItem == null) return;
            int t = unitTypeList.SelectedIndex;
            int rec = ufoTables.AgentTypeTable + t * 106;
            loadingType = true;
            for (int i = 0; i < TypeStatFields.All.Length; i++)
            {
                var fld = TypeStatFields.All[i];
                if (fld.IsU16)
                {
                    typeBaseBoxes[i].Value = Bin.U16(ufoFile.Data, rec + fld.Offset);
                    typeIncBoxes[i].Value = Bin.U16(ufoFile.Data, rec + fld.Offset + 2);
                }
                else
                {
                    typeBaseBoxes[i].Value = ufoFile.Data[rec + fld.Offset];
                    typeIncBoxes[i].Value = ufoFile.Data[rec + fld.Offset + 1];
                }
            }
            string[] mv = { "Stationary", "Standard (walks)", "?", "Flying", "?", "Large (walks)", "?", "Large (flying)" };
            int m = ufoFile.Data[rec + 62];
            movementLabel.Text = "Movement type: " + (m >= 0 && m < mv.Length ? mv[m] : m.ToString()) + "   (read-only - changing movement types tends to break units)";
            loadingType = false;
        }
        void TypeStatChanged(int field, bool isBase, int value)
        {
            // Same placeholder-row guard as the vehicle tab.
            if (loadingType || ufoTables == null || ufoTables.AgentTypeTable < 0 || unitTypeList.SelectedItem == null) return;
            int t = unitTypeList.SelectedIndex;
            var fld = TypeStatFields.All[field];
            WriteTypeStat(ufoTables, ufoFile, t, fld, isBase, value);
            if (tacTables != null && tacTables.AgentTypeTable >= 0)
                WriteTypeStat(tacTables, tacFile, t, fld, isBase, value);
            RefreshSaveButton();
        }
        static void WriteTypeStat(ExeTables tables, GameFile file, int t, TypeStatField fld, bool isBase, int value)
        {
            int rec = tables.AgentTypeTable + t * 106;
            if (fld.IsU16) Bin.PutU16(file.Data, rec + fld.Offset + (isBase ? 0 : 2), value);
            else file.Data[rec + fld.Offset + (isBase ? 0 : 1)] = (byte)value;
            file.Dirty = true;
        }

        // ================= BASE LAYOUTS TAB (EXE) =================
        void BuildLayoutsTab()
        {
            var page = new TabPage("Base Layouts (EXE)");
            tabs.TabPages.Add(page);
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(6) };
            top.Controls.Add(new Label { Text = "Layout:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
            layoutPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
            for (int i = 0; i < 16; i++) layoutPicker.Items.Add("Layout " + i);
            layoutPicker.SelectedIndex = 0;
            layoutPicker.SelectedIndexChanged += (s, e) => { currentLayout = layoutPicker.SelectedIndex; RefreshLayoutGrid(); };
            top.Controls.Add(layoutPicker);
            var openOne = new Button { Text = "Open this layout fully", AutoSize = true };
            openOne.Click += (s, e) => OpenLayouts(false);
            var openAll = new Button { Text = "Open ALL layouts fully", AutoSize = true };
            openAll.Click += (s, e) => OpenLayouts(true);
            top.Controls.Add(openOne);
            top.Controls.Add(openAll);
            page.Controls.Add(top);

            var legend = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(6, 4, 0, 0) };
            legend.Controls.Add(new Label { Text = "Legend:  ", AutoSize = true, Padding = new Padding(0, 3, 0, 0) });
            legend.Controls.Add(new Label { Text = "  Buildable  ", AutoSize = true, BackColor = Color.MediumSeaGreen, Padding = new Padding(0, 3, 0, 0) });
            legend.Controls.Add(new Label { Text = "  Blocked / no planning permission  ", AutoSize = true, BackColor = Color.FromArgb(60, 60, 60), ForeColor = Color.White, Padding = new Padding(0, 3, 0, 0) });
            legend.Controls.Add(new Label { Text = "  L = Access Lift (fixed)  ", AutoSize = true, BackColor = Color.Gold, Padding = new Padding(0, 3, 0, 0) });
            page.Controls.Add(legend);

            var gridPanel = new Panel { Dock = DockStyle.Top, Height = 340, Padding = new Padding(6) };
            page.Controls.Add(gridPanel);
            layoutCells = new Button[8, 8];
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int cx = x, cy = y;
                    var b = new Button { Location = new Point(6 + x * 40, 6 + y * 40), Width = 38, Height = 38, FlatStyle = FlatStyle.Flat };
                    b.Click += (s, e) => ToggleLayoutCell(cx, cy);
                    gridPanel.Controls.Add(b);
                    layoutCells[x, y] = b;
                }
            page.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                Text = "WHAT THIS IS\r\nEach base building type in the game uses one of these 16 footprint layouts. The layout is the building's 'planning permission': facilities can only be built on green cells, and the gold 'L' is the Access Lift, which every base needs and which cannot move.\r\n\r\nWHAT YOUR CHANGES MEAN\r\n* Turning a dark cell green lets you build a facility on that square in-game.\r\n* Turning a green cell dark forbids building there (existing facilities on it in a current save may behave oddly - the 'Your Bases' tab edits the actual built facilities).\r\n* Layouts are SHARED: several buildings can use the same layout, so opening layout 7 opens every building that uses layout 7, not just one base.\r\n* 'Open ALL layouts fully' is the no-fuss option: every base gets the full 8x8 grid.\r\n\r\nClick cells to toggle them. EXE change: fully quit and restart the game after saving." });
        }
        void RefreshLayoutGrid()
        {
            if (ufoTables == null || ufoTables.LayoutTable < 0) return;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    byte v = ufoFile.Data[ufoTables.LayoutTable + currentLayout * 64 + y * 8 + x];
                    var b = layoutCells[x, y];
                    b.Text = v == 2 ? "L" : "";
                    b.BackColor = v == 0 ? Color.FromArgb(60, 60, 60) : (v == 2 ? Color.Gold : Color.MediumSeaGreen);
                    b.ForeColor = v == 0 ? Color.Gray : Color.Black;
                }
        }
        void ToggleLayoutCell(int x, int y)
        {
            if (ufoTables == null || ufoTables.LayoutTable < 0) return;
            int o = ufoTables.LayoutTable + currentLayout * 64 + y * 8 + x;
            if (ufoFile.Data[o] == 2) return; // lift is fixed
            ufoFile.Data[o] = ufoFile.Data[o] == 0 ? (byte)1 : (byte)0;
            ufoFile.Dirty = true;
            RefreshLayoutGrid();
            RefreshSaveButton();
        }
        void OpenLayouts(bool all)
        {
            if (ufoTables == null || ufoTables.LayoutTable < 0) return;
            for (int l = 0; l < 16; l++)
            {
                if (!all && l != currentLayout) continue;
                for (int i = 0; i < 64; i++)
                {
                    int o = ufoTables.LayoutTable + l * 64 + i;
                    if (ufoFile.Data[o] == 0) ufoFile.Data[o] = 1;
                }
            }
            ufoFile.Dirty = true;
            RefreshLayoutGrid();
            RefreshSaveButton();
            SetStatus((all ? "All 16 layouts" : "Layout " + currentLayout) + " opened fully. Save, then fully quit and restart the game.");
        }

        // ================= shared small helpers =================
        NumericUpDown NumBox(Control parent, string label, int x, int y, int max, EventHandler onChange)
        {
            parent.Controls.Add(new Label { Text = label, Location = new Point(x, y + 3), Width = 130, AutoSize = false });
            var b = new NumericUpDown { Location = new Point(x + 132, y), Width = 74, Minimum = 0, Maximum = max };
            if (onChange != null) b.ValueChanged += onChange;
            parent.Controls.Add(b);
            return b;
        }
        static void SetNum(NumericUpDown b, int v)
        {
            if (v < b.Minimum) v = (int)b.Minimum;
            if (v > b.Maximum) v = (int)b.Maximum;
            b.Value = v;
        }

        // ================= WEAPONS & EQUIPMENT TAB (EXE) =================
        void BuildEquipTab()
        {
            var page = new TabPage("Weapons & Equipment (EXE)");
            tabs.TabPages.Add(page);
            equipList = new ListBox { Dock = DockStyle.Left, Width = 250 };
            equipList.SelectedIndexChanged += (s, e) => LoadSelectedEquip();
            page.Controls.Add(equipList);
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            page.Controls.Add(right); right.BringToFront();
            equipKindLabel = new Label { Dock = DockStyle.Top, Height = 22, Font = new Font(Font, FontStyle.Bold) };
            right.Controls.Add(equipKindLabel);
            var common = new Panel { Dock = DockStyle.Top, Height = 32 };
            right.Controls.Add(common);
            eqScoreBox = NumBox(common, "Score", 0, 2, 65535, (s, e) => EquipChanged());
            eqWeightBox = NumBox(common, "Weight", 215, 2, 65535, (s, e) => EquipChanged());
            eqStoreBox = NumBox(common, "Store space", 430, 2, 255, (s, e) => EquipChanged());

            eqArmorPanel = new Panel { Dock = DockStyle.Top, Height = 66 };
            right.Controls.Add(eqArmorPanel);
            eqProtBox = NumBox(eqArmorPanel, "Armour protection", 0, 2, 255, (s, e) => EquipChanged());
            eqDmgModBox = NumBox(eqArmorPanel, "Damage modifier set", 215, 2, 255, (s, e) => EquipChanged());
            eqArmorPanel.Controls.Add(new Label { Text = "Protection is how much damage the piece absorbs. The damage modifier set selects which row of the damage-modifier table applies (which damage types it resists).", Location = new Point(0, 32), Width = 640, Height = 30 });

            eqWeaponPanel = new Panel { Dock = DockStyle.Top, Height = 302 };
            right.Controls.Add(eqWeaponPanel);
            eqAmmoPayloadBoxes = new ComboBox[3];
            eqAmmoRoundsBoxes = new NumericUpDown[3];
            eqAmmoRechBoxes = new NumericUpDown[3];
            for (int k = 0; k < 3; k++)
            {
                int slot = k;
                eqWeaponPanel.Controls.Add(new Label { Text = "Ammo slot " + (k + 1) + " payload:", Location = new Point(0, 4 + k * 28), Width = 110 });
                var cb = new ComboBox { Location = new Point(112, 2 + k * 28), Width = 210, DropDownStyle = ComboBoxStyle.DropDownList };
                cb.SelectedIndexChanged += (s, e) => { EquipChanged(); if (!loadingEquip && cb.SelectedIndex > 0) { eqPayloadPicker.SelectedIndex = cb.SelectedIndex - 1; } };
                eqWeaponPanel.Controls.Add(cb);
                eqAmmoPayloadBoxes[k] = cb;
                eqWeaponPanel.Controls.Add(new Label { Text = "Rounds:", Location = new Point(330, 4 + k * 28), Width = 48 });
                var rb = new NumericUpDown { Location = new Point(380, 2 + k * 28), Width = 58, Minimum = 0, Maximum = 255 };
                rb.ValueChanged += (s, e) => EquipChanged();
                eqWeaponPanel.Controls.Add(rb); eqAmmoRoundsBoxes[k] = rb;
                eqWeaponPanel.Controls.Add(new Label { Text = "Recharge:", Location = new Point(446, 4 + k * 28), Width = 58 });
                var ch = new NumericUpDown { Location = new Point(506, 2 + k * 28), Width = 58, Minimum = 0, Maximum = 255 };
                ch.ValueChanged += (s, e) => EquipChanged();
                eqWeaponPanel.Controls.Add(ch); eqAmmoRechBoxes[k] = ch;
            }
            eqWeaponPanel.Controls.Add(new Label { Text = "Edit a payload (the actual shot: damage, accuracy, range...):", Location = new Point(0, 90), Width = 320 });
            eqPayloadPicker = new ComboBox { Location = new Point(0, 112), Width = 320, DropDownStyle = ComboBoxStyle.DropDownList };
            eqPayloadPicker.SelectedIndexChanged += (s, e) => LoadPayloadFields();
            eqWeaponPanel.Controls.Add(eqPayloadPicker);
            eqPayloadBoxes = new NumericUpDown[AgentEquipTables.PayloadFieldNames.Length];
            // field layout: Speed, Damage, Accuracy | Fire delay, Guided, Turn rate | Range, TTL, Damage type | Trigger type
            var layoutIdx = new[] { 0, 1, -1, 2, 3, 4, 5, 6, 7, 8 };
            for (int slot = 0; slot < 10; slot++)
            {
                int col = slot % 3, row = slot / 3;
                if (layoutIdx[slot] < 0)
                    eqPayloadAccBox = NumBox(eqWeaponPanel, "Accuracy (real %)", col * 215, 140 + row * 26, 100, (s, e) => PayloadChanged());
                else
                    eqPayloadBoxes[layoutIdx[slot]] = NumBox(eqWeaponPanel, AgentEquipTables.PayloadFieldNames[layoutIdx[slot]], col * 215, 140 + row * 26, 65535, (s, e) => PayloadChanged());
            }

            eqWeaponPanel.Controls.Add(new Label { Text = "Set damage for ALL this weapon's ammo payloads:", Location = new Point(0, 254), Width = 252 });
            eqWeaponDmgBox = new NumericUpDown { Location = new Point(254, 252), Width = 70, Minimum = 0, Maximum = 65535 };
            eqWeaponPanel.Controls.Add(eqWeaponDmgBox);
            var dmgBtn = new Button { Text = "Apply damage to all payloads", Location = new Point(332, 250), Width = 200 };
            dmgBtn.Click += (s, e) => ApplyWeaponDamageToAllPayloads();
            eqWeaponPanel.Controls.Add(dmgBtn);
            eqWeaponPanel.Controls.Add(new Label { Text = "One damage value for every ammo type at once - e.g. all three Toxigun toxins (A/B/C).", Location = new Point(0, 278), Width = 640 });

            eqGeneralPanel = new Panel { Dock = DockStyle.Top, Height = 66 };
            right.Controls.Add(eqGeneralPanel);
            eqGenEffBox = NumBox(eqGeneralPanel, "Effect / payload #", 0, 2, 255, (s, e) => EquipChanged());
            eqGenRoundsBox = NumBox(eqGeneralPanel, "Charges / rounds", 215, 2, 255, (s, e) => EquipChanged());
            eqGenRechBox = NumBox(eqGeneralPanel, "Recharge", 430, 2, 255, (s, e) => EquipChanged());
            eqGeneralPanel.Controls.Add(new Label { Text = "General items (clips, pods, gadgets) carry one payload/charge setting: which payload they deliver, how many charges, and how fast they recharge. Clips feed the weapon whose ammo type matches. WARNING: clip rounds are a SIGNED byte in-game - 127 is the max; higher values wrap negative and the clip becomes unusable.", Location = new Point(0, 32), Width = 640, Height = 30 });

            right.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                Text = "Every agent weapon, clip, grenade, gadget and armour piece in the game, from the equipment tables inside UFO2P.EXE and TACP.EXE (kept in sync on save, like the game does).\r\n\r\nHow a gun works: the weapon record says which PAYLOADS it can fire (one per ammo slot) and how many rounds of each it holds. The payload is the actual shot - its damage, accuracy, fire delay and range live there. Energy weapons (Laser Sniper Gun, Plasma Gun) fire their payload directly and 'recharge' instead of using clips.\r\n\r\nPayload accuracy is stored as 100 minus the real percentage (a quirk of the game's data, the same family of inversion as the type-table agent accuracy). This editor shows and edits the REAL percentage: 96% is stored as 4. Higher is better.\r\n\r\nPayloads are named after the clip that delivers them. Example - the TOXIGUN: its A, B and C clips deliver payloads 19, 20 and 21 (stock damage 50/65/85, accuracy 40%). To make it the most powerful agent weapon in the game, raise each toxin payload's Damage (and Accuracy, if you like) in the payload editor - or set one damage value for all three toxins at once with 'Apply damage to all payloads'.\r\n\r\nCLIP ROUNDS LIMIT: a clip's 'Charges / rounds' and the weapon's per-slot 'Rounds' must be 127 or less, and the two should match (stock Toxigun: 16 and 16). The game reads clip rounds as a signed byte, so a value like 200 shows up in-game as a negative number - the clip displays a negative count, is greyed out and cannot be loaded. Edits to these boxes are capped at 127; an existing higher value is shown as-is and left untouched until you change it. (Pod charges are a separate 0-255 scale and are not affected.)\r\n\r\nEXE change: fully quit and restart the game after saving." });
        }
        void RefreshEquipList()
        {
            equipList.Items.Clear();
            if (ufoEquip == null || !ufoEquip.Found) { equipList.Items.Add("(no UFO2P.EXE loaded)"); return; }
            for (int i = 0; i < 87; i++)
            {
                int t = ufoEquip.ItemType(ufoFile.Data, i);
                string kind = t == 0 ? "armour" : t == 1 ? "weapon" : t == 2 ? "item" : "empty";
                equipList.Items.Add(AgentEquipTables.ItemNames[i] + "  (" + kind + ")");
            }
            if (equipList.Items.Count > 0) equipList.SelectedIndex = 0;
        }
        void LoadSelectedEquip()
        {
            if (ufoEquip == null || !ufoEquip.Found || equipList.SelectedItem == null) return;
            int item = equipList.SelectedIndex;
            var d = ufoFile.Data;
            int rec = ufoEquip.ItemRec(item);
            int type = ufoEquip.ItemType(d, item);
            int didx = ufoEquip.ItemDataIdx(d, item);
            loadingEquip = true;
            equipKindLabel.Text = AgentEquipTables.ItemNames[item] + "   -   " +
                (type == 0 ? "Armour piece" : type == 1 ? "Weapon / throwable" : type == 2 ? "General item / ammo" : "Empty slot");
            SetNum(eqScoreBox, Bin.U16(d, rec));
            SetNum(eqWeightBox, Bin.U16(d, rec + 4));
            SetNum(eqStoreBox, d[rec + 12]);
            eqArmorPanel.Visible = type == 0;
            eqWeaponPanel.Visible = type == 1;
            eqGeneralPanel.Visible = type == 2;
            if (type == 0 && didx < 15)
            {
                SetNum(eqProtBox, d[rec + 13]);
                SetNum(eqDmgModBox, d[ufoEquip.ArmorRec(didx) + 5]);
            }
            if (type == 1 && didx < 36)
            {
                int wrec = ufoEquip.WeaponRec(didx);
                for (int k = 0; k < 3; k++)
                {
                    var cb = eqAmmoPayloadBoxes[k];
                    cb.Items.Clear();
                    cb.Items.Add("None");
                    for (int p = 0; p < 44; p++) cb.Items.Add(PayloadEntry(p));
                    int eff = d[wrec + k];
                    cb.SelectedIndex = eff < 44 ? eff + 1 : 0;
                    SetNum(eqAmmoRoundsBoxes[k], d[wrec + 3 + k]);
                    loadedAmmoRounds[k] = d[wrec + 3 + k];
                    SetNum(eqAmmoRechBoxes[k], d[wrec + 6 + k]);
                }
                eqPayloadPicker.Items.Clear();
                for (int p = 0; p < 44; p++) eqPayloadPicker.Items.Add(PayloadEntry(p));
                int first = d[wrec]; if (first > 43) first = 0;
                eqPayloadPicker.SelectedIndex = first;
                LoadPayloadFields();
            }
            if (type == 2 && didx < 41)
            {
                int grec = ufoEquip.GeneralRec(didx);
                SetNum(eqGenEffBox, d[grec]);
                SetNum(eqGenRoundsBox, d[grec + 1]);
                loadedGenRounds = d[grec + 1];
                SetNum(eqGenRechBox, d[grec + 2]);
            }
            loadingEquip = false;
        }
        // Payload display names: a payload is named after the clip/magazine item
        // that delivers it (general table: a type-2 item's general record byte 0
        // is the payload it feeds - e.g. Toxigun A-Clip -> payload 19), else after
        // a weapon that fires it directly (energy weapons), else left anonymous.
        string[] BuildPayloadNames()
        {
            var names = new string[44];
            var d = ufoFile.Data;
            for (int item = 0; item < 87; item++)
            {
                if (ufoEquip.ItemType(d, item) != 2) continue;
                int didx = ufoEquip.ItemDataIdx(d, item);
                if (didx >= 41) continue;
                int p = d[ufoEquip.GeneralRec(didx)];
                if (p < 44 && names[p] == null) names[p] = AgentEquipTables.ItemNames[item];
            }
            for (int item = 0; item < 87; item++)
            {
                if (ufoEquip.ItemType(d, item) != 1) continue;
                int didx = ufoEquip.ItemDataIdx(d, item);
                if (didx >= 36) continue;
                int wrec = ufoEquip.WeaponRec(didx);
                for (int k = 0; k < 3; k++)
                {
                    int p = d[wrec + k];
                    if (p < 44 && names[p] == null) names[p] = AgentEquipTables.ItemNames[item] + " (direct fire)";
                }
            }
            return names;
        }
        string PayloadEntry(int p)
        {
            if (payloadNames == null) payloadNames = BuildPayloadNames();
            var d = ufoFile.Data;
            int prec = ufoEquip.PayloadRec(p);
            return "Payload " + p + (payloadNames[p] != null ? " - " + payloadNames[p] : "") +
                " (dmg " + Bin.U16(d, prec + 4) + ", acc " + (100 - Bin.U16(d, prec + 6)) + "%, range " + Bin.U16(d, prec + 16) + ")";
        }
        void ApplyWeaponDamageToAllPayloads()
        {
            if (loadingEquip || ufoEquip == null || !ufoEquip.Found || equipList.SelectedItem == null || eqWeaponDmgBox == null) return;
            int item = equipList.SelectedIndex;
            var d = ufoFile.Data;
            if (ufoEquip.ItemType(d, item) != 1) return;
            int didx = ufoEquip.ItemDataIdx(d, item);
            if (didx >= 36) return;
            int wrec = ufoEquip.WeaponRec(didx);
            int dmg = (int)eqWeaponDmgBox.Value;
            var done = new List<int>();
            for (int k = 0; k < 3; k++)
            {
                int p = d[wrec + k];
                if (p > 43 || done.Contains(p)) continue;
                done.Add(p);
                Bin.PutU16(d, ufoEquip.PayloadRec(p) + 4, dmg);
                ufoFile.Dirty = true;
                if (tacEquip != null && tacEquip.Found) { Bin.PutU16(tacFile.Data, tacEquip.PayloadRec(p) + 4, dmg); tacFile.Dirty = true; }
            }
            payloadNames = null; // damage figures changed; rebuild labels
            RefreshSaveButton();
            LoadSelectedEquip();
            SetStatus("Set damage " + dmg + " on " + done.Count + " payload(s) of " + AgentEquipTables.ItemNames[item] + ". Remember to save.");
        }
        void LoadPayloadFields()
        {
            if (ufoEquip == null || !ufoEquip.Found || eqPayloadPicker.SelectedItem == null) return;
            int p = eqPayloadPicker.SelectedIndex;
            var d = ufoFile.Data;
            int prec = ufoEquip.PayloadRec(p);
            loadingEquip = true;
            for (int i = 0; i < AgentEquipTables.PayloadFieldNames.Length; i++)
                SetNum(eqPayloadBoxes[i], Bin.U16(d, prec + AgentEquipTables.PayloadFieldOffsets[i]));
            SetNum(eqPayloadAccBox, 100 - Bin.U16(d, prec + 6));
            loadingEquip = false;
        }
        void PayloadChanged()
        {
            if (loadingEquip || ufoEquip == null || !ufoEquip.Found || eqPayloadPicker.SelectedItem == null) return;
            int p = eqPayloadPicker.SelectedIndex;
            WritePayload(ufoEquip, ufoFile, p);
            if (tacEquip != null && tacEquip.Found) WritePayload(tacEquip, tacFile, p);
            RefreshSaveButton();
        }
        void WritePayload(AgentEquipTables t, GameFile f, int p)
        {
            int prec = t.PayloadRec(p);
            for (int i = 0; i < AgentEquipTables.PayloadFieldNames.Length; i++)
                Bin.PutU16(f.Data, prec + AgentEquipTables.PayloadFieldOffsets[i], (int)eqPayloadBoxes[i].Value);
            Bin.PutU16(f.Data, prec + 6, 100 - (int)eqPayloadAccBox.Value);
            f.Dirty = true;
        }
        void EquipChanged()
        {
            if (loadingEquip || ufoEquip == null || !ufoEquip.Found || equipList.SelectedItem == null) return;
            // Cap NEW rounds/charges edits at 127 (signed byte in-game).
            // A pre-existing higher value is shown as-is and preserved;
            // earlier versions silently clamped it to 127 on any edit.
            bool capped = false;
            loadingEquip = true;
            for (int k = 0; k < 3; k++)
                if (eqAmmoRoundsBoxes[k].Value > 127 && (int)eqAmmoRoundsBoxes[k].Value != loadedAmmoRounds[k])
                { eqAmmoRoundsBoxes[k].Value = 127; capped = true; }
            if (eqGenRoundsBox.Value > 127 && (int)eqGenRoundsBox.Value != loadedGenRounds)
            { eqGenRoundsBox.Value = 127; capped = true; }
            loadingEquip = false;
            if (capped) SetStatus("Rounds capped at 127 - clip rounds are a signed byte in-game; higher values wrap negative and the clip becomes unusable.");
            WriteEquipItem(ufoEquip, ufoFile);
            if (tacEquip != null && tacEquip.Found) WriteEquipItem(tacEquip, tacFile);
            RefreshSaveButton();
        }
        void WriteEquipItem(AgentEquipTables t, GameFile f)
        {
            int item = equipList.SelectedIndex;
            var d = f.Data;
            int rec = t.ItemRec(item);
            int type = t.ItemType(d, item);
            int didx = t.ItemDataIdx(d, item);
            Bin.PutU16(d, rec, (int)eqScoreBox.Value);
            Bin.PutU16(d, rec + 4, (int)eqWeightBox.Value);
            d[rec + 12] = (byte)eqStoreBox.Value;
            if (type == 0 && didx < 15)
            {
                d[rec + 13] = (byte)eqProtBox.Value;
                d[t.ArmorRec(didx) + 4] = (byte)eqProtBox.Value;
                d[t.ArmorRec(didx) + 5] = (byte)eqDmgModBox.Value;
            }
            else if (type == 1 && didx < 36)
            {
                int wrec = t.WeaponRec(didx);
                for (int k = 0; k < 3; k++)
                {
                    int sel = eqAmmoPayloadBoxes[k].SelectedIndex;
                    d[wrec + k] = (byte)(sel <= 0 ? 255 : sel - 1);
                    d[wrec + 3 + k] = (byte)eqAmmoRoundsBoxes[k].Value;
                    d[wrec + 6 + k] = (byte)eqAmmoRechBoxes[k].Value;
                }
            }
            else if (type == 2 && didx < 41)
            {
                int grec = t.GeneralRec(didx);
                d[grec] = (byte)eqGenEffBox.Value;
                d[grec + 1] = (byte)eqGenRoundsBox.Value;
                d[grec + 2] = (byte)eqGenRechBox.Value;
            }
            f.Dirty = true;
        }

        // ================= VEHICLE EQUIPMENT TAB (EXE) =================
        void BuildVehEquipTab()
        {
            var page = new TabPage("Vehicle Equipment (EXE)");
            tabs.TabPages.Add(page);
            vehEqList = new ListBox { Dock = DockStyle.Left, Width = 250 };
            vehEqList.SelectedIndexChanged += (s, e) => LoadSelectedVehEq();
            page.Controls.Add(vehEqList);
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            page.Controls.Add(right); right.BringToFront();
            vehEqKindLabel = new Label { Dock = DockStyle.Top, Height = 22, Font = new Font(Font, FontStyle.Bold) };
            right.Controls.Add(vehEqKindLabel);
            var common = new Panel { Dock = DockStyle.Top, Height = 32 };
            right.Controls.Add(common);
            veWeightBox = NumBox(common, "Weight", 0, 2, 65535, (s, e) => VehEqChanged());
            veMaxAmmoBox = NumBox(common, "Max ammo", 215, 2, 65535, (s, e) => VehEqChanged());
            veStoreBox = NumBox(common, "Store space", 430, 2, 65535, (s, e) => VehEqChanged());

            veWeaponPanel = new Panel { Dock = DockStyle.Top, Height = 130 };
            right.Controls.Add(veWeaponPanel);
            veWepDmgBox = NumBox(veWeaponPanel, "Damage", 0, 2, 65535, (s, e) => VehEqChanged());
            veWepAccBox = NumBox(veWeaponPanel, "Accuracy (real %)", 215, 2, 100, (s, e) => VehEqChanged());
            veWepDelayBox = NumBox(veWeaponPanel, "Fire delay", 430, 2, 65535, (s, e) => VehEqChanged());
            veWepRangeBox = NumBox(veWeaponPanel, "Range", 0, 30, 65535, (s, e) => VehEqChanged());
            veWepSpeedBox = NumBox(veWeaponPanel, "Projectile speed", 215, 30, 65535, (s, e) => VehEqChanged());
            veWepTurnBox = NumBox(veWeaponPanel, "Turn rate (guidance)", 430, 30, 65535, (s, e) => VehEqChanged());
            veWepTtlBox = NumBox(veWeaponPanel, "Time to live", 0, 58, 65535, (s, e) => VehEqChanged());
            veWepArc1Box = NumBox(veWeaponPanel, "Firing arc (L/R)", 215, 58, 65535, (s, e) => VehEqChanged());
            veWepArc2Box = NumBox(veWeaponPanel, "Firing arc (U/D)", 430, 58, 65535, (s, e) => VehEqChanged());
            veWepPdBox = NumBox(veWeaponPanel, "Point defence", 0, 86, 65535, (s, e) => VehEqChanged());
            veWepGuidedBox = new CheckBox { Text = "Guided (homing)", Location = new Point(215, 88), Width = 150 };
            veWepGuidedBox.CheckedChanged += (s, e) => VehEqChanged();
            veWeaponPanel.Controls.Add(veWepGuidedBox);

            veEnginePanel = new Panel { Dock = DockStyle.Top, Height = 40 };
            right.Controls.Add(veEnginePanel);
            veEngPowerBox = NumBox(veEnginePanel, "Engine power", 0, 2, 100000000, (s, e) => VehEqChanged());
            veEngSpeedBox = NumBox(veEnginePanel, "Top speed", 215, 2, 65535, (s, e) => VehEqChanged());
            veEnginePanel.Controls.Add(new Label { Text = "This is where a human craft's speed actually comes from: the fitted engine, not the ship type table.", Location = new Point(430, 5), Width = 300, Height = 30 });

            veGeneralPanel = new Panel { Dock = DockStyle.Top, Height = 92 };
            right.Controls.Add(veGeneralPanel);
            veGenBoxes = new NumericUpDown[VehicleEquipTables.GeneralFieldNames.Length];
            for (int i = 0; i < VehicleEquipTables.GeneralFieldNames.Length; i++)
            {
                int col = i % 3, row = i / 3;
                veGenBoxes[i] = NumBox(veGeneralPanel, VehicleEquipTables.GeneralFieldNames[i], col * 215, 2 + row * 28, 65535, (s, e) => VehEqChanged());
            }
            right.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                Text = "Equipment fitted to vehicles: their weapons, engines and utility modules, from UFO2P.EXE.\r\n\r\n* Weapons: the damage, accuracy, range and fire delay of every craft gun and missile. Accuracy is again stored as 100 minus the real percentage; the editor shows the real %.\r\n* Engines: power and top speed for the SD (air) and Metro (ground) engine lines - raising these is the real way to make a Valkyrie or Hawk faster.\r\n* General modules: weapons control (accuracy modifier), cargo/passenger/bio modules, missile jamming - and the SHIELDS: 'Shielding' on the Small/Large Disruption Shield is the shield strength value (stock 200 / 400).\r\n\r\nThese are the stats of the equipment TYPE. Which equipment a specific craft has fitted is chosen in-game; this editor does not rewire fitted loadouts.\r\n\r\nEXE change: fully quit and restart the game after saving." });
        }
        void RefreshVehEqList()
        {
            vehEqList.Items.Clear();
            if (vehEq == null || !vehEq.Found) { vehEqList.Items.Add("(no UFO2P.EXE loaded)"); return; }
            for (int i = 0; i < 48; i++)
            {
                int t = vehEq.ItemType(ufoFile.Data, i);
                string kind = t == 0 ? "engine" : t == 1 ? "weapon" : "module";
                vehEqList.Items.Add(VehicleEquipTables.ItemNames[i] + "  (" + kind + ")");
            }
            if (vehEqList.Items.Count > 0) vehEqList.SelectedIndex = 0;
        }
        void LoadSelectedVehEq()
        {
            if (vehEq == null || !vehEq.Found || vehEqList.SelectedItem == null) return;
            int item = vehEqList.SelectedIndex;
            var d = ufoFile.Data;
            int rec = vehEq.ItemRec(item);
            int type = vehEq.ItemType(d, item);
            int didx = vehEq.ItemDataIdx(d, item);
            loadingVehEq = true;
            vehEqKindLabel.Text = VehicleEquipTables.ItemNames[item] + "   -   " + (type == 0 ? "Engine" : type == 1 ? "Vehicle weapon" : "Utility module");
            SetNum(veWeightBox, Bin.U16(d, rec + 4));
            SetNum(veMaxAmmoBox, Bin.U16(d, rec + 6));
            SetNum(veStoreBox, Bin.U16(d, rec + 22));
            veWeaponPanel.Visible = type == 1;
            veEnginePanel.Visible = type == 0;
            veGeneralPanel.Visible = type == 2;
            if (type == 1 && didx < VehicleEquipTables.WeaponCount)
            {
                int w = vehEq.WeaponRec(didx);
                SetNum(veWepSpeedBox, Bin.U16(d, w));
                SetNum(veWepDmgBox, Bin.U16(d, w + 4));
                SetNum(veWepAccBox, 100 - Bin.U16(d, w + 6));
                SetNum(veWepDelayBox, Bin.U16(d, w + 8));
                veWepGuidedBox.Checked = Bin.U16(d, w + 12) != 0;
                SetNum(veWepTurnBox, Bin.U16(d, w + 14));
                SetNum(veWepRangeBox, Bin.U16(d, w + 16));
                SetNum(veWepTtlBox, Bin.U16(d, w + 18));
                SetNum(veWepArc1Box, Bin.U16(d, w + 20));
                SetNum(veWepArc2Box, Bin.U16(d, w + 22));
                SetNum(veWepPdBox, Bin.U16(d, w + 24));
            }
            if (type == 0 && vehEq.EngineData >= 0 && didx < 11)
            {
                int er = vehEq.EngineRec(didx);
                SetNum(veEngPowerBox, Bin.U16(d, er) | (Bin.U16(d, er + 2) << 16));
                SetNum(veEngSpeedBox, Bin.U16(d, er + 4));
            }
            if (type == 2 && vehEq.GeneralData >= 0 && didx < 13)
            {
                int gr = vehEq.GeneralRec(didx);
                for (int i = 0; i < 9; i++) SetNum(veGenBoxes[i], Bin.U16(d, gr + i * 2));
            }
            loadingVehEq = false;
        }
        void VehEqChanged()
        {
            if (loadingVehEq || vehEq == null || !vehEq.Found || vehEqList.SelectedItem == null) return;
            int item = vehEqList.SelectedIndex;
            var d = ufoFile.Data;
            int rec = vehEq.ItemRec(item);
            int type = vehEq.ItemType(d, item);
            int didx = vehEq.ItemDataIdx(d, item);
            Bin.PutU16(d, rec + 4, (int)veWeightBox.Value);
            Bin.PutU16(d, rec + 6, (int)veMaxAmmoBox.Value);
            Bin.PutU16(d, rec + 22, (int)veStoreBox.Value);
            if (type == 1 && didx < VehicleEquipTables.WeaponCount)
            {
                int w = vehEq.WeaponRec(didx);
                Bin.PutU16(d, w, (int)veWepSpeedBox.Value);
                Bin.PutU16(d, w + 4, (int)veWepDmgBox.Value);
                Bin.PutU16(d, w + 6, 100 - (int)veWepAccBox.Value);
                Bin.PutU16(d, w + 8, (int)veWepDelayBox.Value);
                Bin.PutU16(d, w + 12, veWepGuidedBox.Checked ? 1 : 0);
                Bin.PutU16(d, w + 14, (int)veWepTurnBox.Value);
                Bin.PutU16(d, w + 16, (int)veWepRangeBox.Value);
                Bin.PutU16(d, w + 18, (int)veWepTtlBox.Value);
                Bin.PutU16(d, w + 20, (int)veWepArc1Box.Value);
                Bin.PutU16(d, w + 22, (int)veWepArc2Box.Value);
                Bin.PutU16(d, w + 24, (int)veWepPdBox.Value);
            }
            else if (type == 0 && vehEq.EngineData >= 0 && didx < 11)
            {
                int er = vehEq.EngineRec(didx);
                int pw = (int)veEngPowerBox.Value;
                Bin.PutU16(d, er, pw & 0xFFFF);
                Bin.PutU16(d, er + 2, (pw >> 16) & 0xFFFF);
                Bin.PutU16(d, er + 4, (int)veEngSpeedBox.Value);
            }
            else if (type == 2 && vehEq.GeneralData >= 0 && didx < 13)
            {
                int gr = vehEq.GeneralRec(didx);
                for (int i = 0; i < 9; i++) Bin.PutU16(d, gr + i * 2, (int)veGenBoxes[i].Value);
            }
            ufoFile.Dirty = true;
            RefreshSaveButton();
        }

        // ================= YOUR BASES TAB (savegame) =================
        void BuildBasesTab()
        {
            var page = new TabPage("Your Bases (savegame)");
            tabs.TabPages.Add(page);
            baseList = new ListBox { Dock = DockStyle.Left, Width = 200 };
            baseList.SelectedIndexChanged += (s, e) => { selBaseX = -1; selBaseY = -1; RefreshBaseGrid(); };
            page.Controls.Add(baseList);
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            page.Controls.Add(right); right.BringToFront();
            right.Controls.Add(new Label { Dock = DockStyle.Top, Height = 34, Text =
                "EXPERIMENTAL: this edits the facilities actually built in your bases, stored in the savegame. Removals are well understood; placements write the same grid codes the game itself uses. Always test on a copy of the save first (the editor backs up automatically on save)." });
            baseInfoLabel = new Label { Dock = DockStyle.Top, Height = 40, Font = new Font(Font, FontStyle.Bold) };
            right.Controls.Add(baseInfoLabel);
            var gridPanel = new Panel { Dock = DockStyle.Top, Height = 320, Padding = new Padding(4) };
            right.Controls.Add(gridPanel);
            baseCells = new Button[8, 8];
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int cx = x, cy = y;
                    var b = new Button { Location = new Point(4 + x * 66, 4 + y * 39), Width = 64, Height = 37, FlatStyle = FlatStyle.Flat, Font = new Font(Font.FontFamily, 7.5f) };
                    b.Click += (s, e) => { selBaseX = cx; selBaseY = cy; RefreshBaseGrid(); };
                    gridPanel.Controls.Add(b);
                    baseCells[x, y] = b;
                }
            var editRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 4, 0, 0) };
            editRow.Controls.Add(new Label { Text = "Facility:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
            baseFacilityBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
            foreach (string n in SaveBases.FacilityNames) baseFacilityBox.Items.Add(n);
            baseFacilityBox.SelectedIndex = 1;
            editRow.Controls.Add(baseFacilityBox);
            var placeBtn = new Button { Text = "Place at selected cell", AutoSize = true };
            placeBtn.Click += (s, e) => PlaceBaseFacility();
            editRow.Controls.Add(placeBtn);
            baseRemoveBtn = new Button { Text = "Remove facility at selected cell", AutoSize = true };
            baseRemoveBtn.Click += (s, e) => RemoveBaseFacility();
            editRow.Controls.Add(baseRemoveBtn);
            right.Controls.Add(editRow);
            right.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                Text = "The grid is the base as the game stores it: gold = Access Lift (fixed, one per base), blue = a built facility (2x2 facilities like the Vehicle Repair Bay show their name on the top-left cell and >> on the other three), salmon '?' = a code found in real bases whose meaning is not yet identified (the editor will not touch those cells), grey = outside the building's layout footprint (building there is allowed by the grid, but the layout in the 'Base Layouts (EXE)' tab normally forbids it - open the layout if you want to use those cells).\r\n\r\nTo MOVE a facility: remove it, then place it on an empty cell. To check a cell, click it - the label above the grid says what is there.\r\n\r\nNote: some bases carry a few of the unidentified codes; in-game they are probably the building's original fittings." });
        }
        SaveBase CurrentBase()
        {
            if (baseList == null || baseList.SelectedItem == null) return null;
            return foundBases[baseList.SelectedIndex];
        }
        void RefreshBaseList()
        {
            baseList.Items.Clear();
            foreach (var b in foundBases) baseList.Items.Add(b.Name);
            if (baseList.Items.Count > 0) baseList.SelectedIndex = 0;
            else if (baseInfoLabel != null) baseInfoLabel.Text = "No bases found in this savegame.";
        }
        void RefreshBaseGrid()
        {
            var b = CurrentBase();
            if (b == null || save == null) return;
            var d = saveFile.Data;
            int layout = (ufoTables != null) ? SaveBases.MatchLayout(d, b, ufoFile.Data, ufoTables.LayoutTable) : -1;
            string sel = "Click a cell to inspect it.";
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    var btn = baseCells[x, y];
                    int ax, ay;
                    int fid = SaveBases.FacilityAt(d, b, x, y, out ax, out ay);
                    byte raw = SaveBases.Cell(d, b, x, y);
                    bool companion = SaveBases.IsCompanion(d, b, x, y);
                    if (raw == 0)
                    {
                        btn.Text = "";
                        bool usable = layout < 0 || ufoFile.Data[ufoTables.LayoutTable + layout * 64 + y * 8 + x] != 0;
                        btn.BackColor = usable ? Color.White : Color.LightGray;
                        btn.ForeColor = Color.Black;
                    }
                    else if (fid == 0) { btn.Text = "Lift"; btn.BackColor = Color.Gold; btn.ForeColor = Color.Black; }
                    else if (fid > 0 && companion) { btn.Text = ">>"; btn.BackColor = Color.LightBlue; btn.ForeColor = Color.Black; }
                    else if (fid > 0) { btn.Text = SaveBases.FacilityShort[fid]; btn.BackColor = Color.SteelBlue; btn.ForeColor = Color.White; }
                    else { btn.Text = "?" + raw; btn.BackColor = Color.Salmon; btn.ForeColor = Color.Black; }
                    btn.FlatAppearance.BorderColor = (x == selBaseX && y == selBaseY) ? Color.Red : Color.Gray;
                    btn.FlatAppearance.BorderSize = (x == selBaseX && y == selBaseY) ? 2 : 1;
                    if (x == selBaseX && y == selBaseY)
                    {
                        if (raw == 0) sel = "Selected cell (" + x + "," + y + "): empty. Choose a facility and press 'Place'.";
                        else if (fid == 0) sel = "Selected cell: the Access Lift. It cannot be moved or removed.";
                        else if (fid > 0) sel = "Selected cell: " + SaveBases.FacilityNames[fid] + (companion ? " (part of the 2x2 facility anchored at " + ax + "," + ay + ")" : "") + ". 'Remove' clears the whole facility.";
                        else sel = "Selected cell: unidentified code " + raw + " (left untouched by this editor).";
                    }
                }
            baseInfoLabel.Text = b.Name + "  (building index " + b.BuildingIndex + (layout >= 0 ? ", matches EXE layout " + layout : "") + ")\r\n" + sel;
            baseRemoveBtn.Enabled = false;
            if (selBaseX >= 0 && selBaseY >= 0)
            {
                int ax, ay;
                int fid = SaveBases.FacilityAt(d, b, selBaseX, selBaseY, out ax, out ay);
                baseRemoveBtn.Enabled = fid > 0;
            }
        }
        void PlaceBaseFacility()
        {
            var b = CurrentBase();
            if (b == null || selBaseX < 0) { SetStatus("Select a base cell first."); return; }
            int fid = baseFacilityBox.SelectedIndex;
            if (fid <= 0) { SetStatus("The Access Lift cannot be placed - each base already has exactly one."); return; }
            if (SaveBases.Place(saveFile, b, selBaseX, selBaseY, fid))
            { RefreshBaseGrid(); RefreshSaveButton(); SetStatus("Placed " + SaveBases.FacilityNames[fid] + " in " + b.Name + ". Save, then load the save in-game to verify."); }
            else SetStatus("Cannot place there: the cell (or its 2x2 footprint) is not empty, or it would fall off the grid.");
        }
        void RemoveBaseFacility()
        {
            var b = CurrentBase();
            if (b == null || selBaseX < 0) return;
            if (SaveBases.RemoveAt(saveFile, b, selBaseX, selBaseY))
            { RefreshBaseGrid(); RefreshSaveButton(); SetStatus("Facility removed from " + b.Name + "."); }
            else SetStatus("That cell cannot be removed (lift or unidentified code).");
        }

        // ================= HELP TAB =================
        void BuildHelpTab()
        {
            var page = new TabPage("Help / About");
            tabs.TabPages.Add(page);
            var tb = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 10) };
            tb.Text =
@"ApocEditor - an enhanced, from-scratch successor to Apoc'd for X-COM Apocalypse.
Built and verified against the GOG version of the game (your build).

WHAT IT EDITS
  * Savegame agents: stats (BOTH stat blocks - see below), armor, maxing,
    and ASSIGNMENT - the Agents tab shows each agent's assignment (Building /
    Vehicle / INACTIVE, with the target named) and can change the type. An
    INACTIVE agent appears in no in-game roster even though the record is
    intact; reactivating restores the type while keeping the target (this
    an agent can sit Inactive with a vehicle as the kept target and
    vanish from every roster; reactivating here restores them).
  * Savegame agent inventories (the Agent Inventory tab): what each agent
    carries, slot by slot - hands, legs, belts, shoulders and the 4x5 back
    pack - with a dropdown per slot, exactly like Apoc'd's Agent
    Inventories screen but keyed by agent. Multi-cell backpack items
    (Medi-kit, Disruptor Shield, launchers...) cover extra cells; the
    editor marks covered cells, clears them when the item is removed and
    refuses placements that would overlap or leave the grid. Each slot's
    Ammo (rounds/charge) and Weapon Type bytes are editable too. Agents
    who have never been deployed have no inventory record yet and are
    shown as such.
  * Savegame vehicles: rename your craft, plus its per-craft hull (current),
    six armour facings, a suspected shield value, and its CITYSCAPE MODEL
    IMAGE. The model a craft is drawn with is stored per craft (copied from
    its type at creation), so a craft whose type was changed afterwards
    keeps the old model's image until the stored model is aligned - the
    Your Vehicles tab shows the stored model, flags mismatches in red, and
    can align it to the type or set any of the 33 models.
  * UFO2P.EXE vehicle types ('ship modifier'): hull, armour, speed, capacity...
  * UFO2P.EXE weapons & equipment: every agent weapon, clip, grenade, gadget
    and armour piece - damage, accuracy, rounds, protection.
  * UFO2P.EXE vehicle equipment: craft weapons, engines and utility modules
    (including shield strength).
  * UFO2P.EXE + TACP.EXE unit types: starting-stat generation tables.
  * UFO2P.EXE base layouts: the buildable footprint of every base building,
    now with a legend.
  * Savegame bases ('Your Bases'): the facilities actually built in your
    bases - inspect, remove and place them on the live grid (experimental).

WHAT IT CANNOT DO (yet)
  * Change which equipment a specific vehicle has fitted (the fitted
    weapons/engines of your ships are not stored in the vehicle records
    in any form pinned down yet). Equipment-type stats are editable
    instead.
  * Edit base stores (item quantities held at each base) or research
    state - neither storage location has been pinned down yet.

THE TWO STAT BLOCKS (why Apoc'd maxing didn't stick)
  Every agent record in a cityscape save stores its stats TWICE:
    1. 'Current' stats at record offset +46 - the values the game displays
       and uses.
    2. A second 'base' copy starting at +58 - the block Apoc'd's BETA savegame editing works on.
  That is consistent with soldiers edited in Apoc'd showing 100s in the tool yet
  stay ordinary in the game. This editor shows both, and its Max buttons
  always write both, so the result actually shows up in-game.

HOW TO USE
  1. Open your game folder (auto-finds UFO2P.EXE and a savegame), or open
     the files individually.
  2. Make edits. Nothing touches disk yet.
  3. Press 'Save all changes'. A timestamped backup of each changed file
     is written to an 'ApocEditorBackups' folder next to that file first.
  4. For EXE changes, fully quit and restart the game (reloading a save is
     not enough - the EXE is read once at launch).

SAFETY
  Tables are located by signature checks, not blind offsets, and the editor
  refuses to treat an unrecognised file as a save. Even so: keep your own
  backup of any save you care about before experimenting.

NOTES
  * Stats are single bytes in the save: 100 is the game's natural cap for
    most stats (training under edited type tables can reach ~140).
  * Accuracy storage differs by location. Weapon payloads and vehicle
    weapons (EXE tables) store 100 minus the real percentage, and this
    editor shows the real % there. AGENT Accuracy in the savegame differs
    BY BLOCK: the Current block holds the value itself (100 = max), the
    Base block holds 100 - value (maxed = a stored 4, the Apoc'd
    convention). Confirmed in-game (Nov 2026): soldiers stored at 100 in
    BOTH blocks showed no accuracy bar and shot without hitting - the
    Base byte was the problem. The stat grids show the stored bytes, so a
    maxed agent reads Accuracy 100 (Current) / 4 (Base), and the Max
    buttons write exactly that, with Stamina 200 and everything else 100.
    (Earlier builds maxed every stat to one flat value, and one build
    inverted Accuracy in both blocks; re-max any soldiers they touched.)
  * 'Your Bases' leaves cells with unidentified codes (shown as ?n)
    strictly alone - they appear in real bases and are probably the
    buildings' original fittings.
  * The vehicle 'Shield (suspected)' field rose 0 -> 100 during a day's
    operations on exactly your shield-fitted front-line craft, but it has
    not been confirmed in-game; if it does nothing, it is something else.
  * The Marsec body armor is the flight unit; replacing it grounds the agent.
  * Vehicle Acceleration/Top speed are 0 for stock human craft in the type
    table - their speed comes from the fitted engine. Alien and dimension
    craft carry real values there.
";
            page.Controls.Add(tb);
        }
    }
}
