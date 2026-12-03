using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace RedragonM917Pro
{
    public class MainForm : Form
    {
        // Dark theme palette
        private static readonly Color BgMain = Color.FromArgb(18, 19, 24);
        private static readonly Color BgCard = Color.FromArgb(27, 29, 37);
        private static readonly Color BgInput = Color.FromArgb(36, 39, 50);
        private static readonly Color BorderSubtle = Color.FromArgb(52, 56, 70);
        private static readonly Color AccentRed = Color.FromArgb(229, 57, 53);
        private static readonly Color AccentRedHover = Color.FromArgb(244, 67, 54);
        private static readonly Color TextPrimary = Color.FromArgb(240, 242, 248);
        private static readonly Color TextMuted = Color.FromArgb(154, 160, 178);
        private static readonly Color GreenOk = Color.FromArgb(34, 197, 94);
        private static readonly Color AmberWarn = Color.FromArgb(245, 158, 11);
        private static readonly Color CyanCharge = Color.FromArgb(56, 189, 248);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private AppSettings _settings;
        private MouseConfig _config = new MouseConfig();
        private bool _hasLoadedConfig = false;
        private bool _updatingUi = false;
        private bool _reallyExit = false;

        // Battery & alert state
        private int _lastKnownBattery = -1;
        private bool _lowAlertSent = false;
        private bool _criticalAlertSent = false;

        // Tray
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayStatusItem;
        private ToolStripMenuItem _trayProfilesMenu;
        private ToolStripMenuItem[] _trayProfileItems = new ToolStripMenuItem[3];
        private Icon _currentTrayIcon;
        private System.Windows.Forms.Timer _pollTimer;

        // Profile bar controls
        private ComboBox _cmbProfile;
        private Button _btnSaveProfile;
        private Button _btnLoadProfile;
        private Button _btnRenameProfile;

        // Header controls
        private Label _lblConnBadge;
        private Label _lblBatteryText;
        private Panel _pnlBatteryFill;
        private Panel _pnlBatteryTrack;
        private Button _btnRefresh;

        // Nav & pages
        private Button[] _navButtons;
        private Panel[] _pages;
        private int _activePage = 0;

        // Tab 0: DPI
        private ComboBox _cmbDpiCount;
        private RadioButton[] _rbStage = new RadioButton[8];
        private NumericUpDown[] _numDpi = new NumericUpDown[8];
        private Button[] _btnColor = new Button[8];
        private Color[] _stageColors = new Color[8];
        private Panel[] _stageRows = new Panel[8];

        // Tab 1: Performance
        private ComboBox _cmbPolling;
        private ComboBox _cmbLod;
        private NumericUpDown _numDebounce;
        private ComboBox _cmbSleep;
        private CheckBox _chkMotionSync;
        private CheckBox _chkAngleSnap;
        private CheckBox _chkRipple;

        // Tab 2: LED & Buttons
        private CheckBox _chkLedEnable;
        private ComboBox _cmbLedMode;
        private TrackBar _trkLedBright;
        private Label _lblLedBrightVal;
        private ComboBox _cmbLedSpeed;
        private ComboBox[] _cmbButtons = new ComboBox[6];

        // Tab 3: Tray & Alerts
        private NumericUpDown _numPollSec;
        private CheckBox _chkLowAlert;
        private NumericUpDown _numLowPct;
        private CheckBox _chkMinToTray;
        private CheckBox _chkStartWin;
        private Label _lblBackupStatus;

        // Footer
        private Label _lblStatus;
        private Button _btnApply;

        private class ButtonOption
        {
            public string Label;
            public ButtonMapping Map;
            public override string ToString() { return Label; }
        }

        private static readonly ButtonOption[] StandardActions = new[]
        {
            new ButtonOption { Label = "Clique Esquerdo", Map = new ButtonMapping(0x01, 0x01, 0x00) },
            new ButtonOption { Label = "Clique Direito",  Map = new ButtonMapping(0x01, 0x02, 0x00) },
            new ButtonOption { Label = "Clique do Meio",  Map = new ButtonMapping(0x01, 0x04, 0x00) },
            new ButtonOption { Label = "Voltar (Lateral)",Map = new ButtonMapping(0x01, 0x08, 0x00) },
            new ButtonOption { Label = "Avançar (Lateral)",Map = new ButtonMapping(0x01, 0x10, 0x00) },
            new ButtonOption { Label = "Ciclo de DPI",    Map = new ButtonMapping(0x02, 0x01, 0x00) },
            new ButtonOption { Label = "DPI +",           Map = new ButtonMapping(0x02, 0x02, 0x00) },
            new ButtonOption { Label = "DPI -",           Map = new ButtonMapping(0x02, 0x03, 0x00) },
            new ButtonOption { Label = "Desativado",      Map = new ButtonMapping(0x00, 0x00, 0x00) }
        };

        private static readonly int[] SleepOptionsSec = new[] { 10, 30, 60, 120, 180, 300, 600, 900, 1800 };
        private static readonly string[] SleepOptionLabels = new[]
        {
            "10 segundos", "30 segundos", "1 minuto", "2 minutos", "3 minutos",
            "5 minutos", "10 minutos", "15 minutos", "30 minutos"
        };

        public MainForm(bool startMinimized)
        {
            _settings = AppSettings.Load();

            Text = "Redragon M917-PRO Control";
            Size = new Size(720, 658);
            MinimumSize = new Size(720, 658);
            MaximumSize = new Size(720, 658);
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgMain;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5f);
            DoubleBuffered = true;

            BuildUi();
            InitTray();
            LoadSettingsToUi();

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = _settings.PollIntervalSeconds * 1000;
            _pollTimer.Tick += (s, e) =>
            {
                if (!_hasLoadedConfig) RefreshAllAsync(true);
                else PollBatteryAsync(false);
            };
            _pollTimer.Start();

            if (startMinimized)
            {
                WindowState = FormWindowState.Minimized;
                ShowInTaskbar = false;
            }

            Load += (s, e) =>
            {
                EnableDarkTitleBar();
                if (startMinimized) Hide();
                RefreshAllAsync(true);
            };
        }

        private void EnableDarkTitleBar()
        {
            try
            {
                int val = 1;
                // DWMWA_USE_IMMUTABLE_DARK_MODE (20 on Win10 2004+, 19 on older Win10)
                if (DwmSetWindowAttribute(Handle, 20, ref val, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref val, sizeof(int));
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.WM_SHOWME)
            {
                RestoreFromTray();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit && _settings.MinimizeToTrayOnClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                return;
            }
            if (_pollTimer != null) _pollTimer.Stop();
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            if (_currentTrayIcon != null) _currentTrayIcon.Dispose();
            base.OnFormClosing(e);
        }

        private void InitTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayStatusItem = new ToolStripMenuItem("Redragon M917-PRO — Verificando...");
            _trayStatusItem.Enabled = false;
            _trayMenu.Items.Add(_trayStatusItem);
            _trayMenu.Items.Add(new ToolStripSeparator());

            var openItem = new ToolStripMenuItem("Abrir Configurações");
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += (s, e) => RestoreFromTray();
            _trayMenu.Items.Add(openItem);

            var refreshItem = new ToolStripMenuItem("Atualizar Bateria Agora");
            refreshItem.Click += (s, e) => PollBatteryAsync(true);
            _trayMenu.Items.Add(refreshItem);

            _trayProfilesMenu = new ToolStripMenuItem("Trocar Perfil");
            for (int i = 0; i < 3; i++)
            {
                int slot = i;
                var pItem = new ToolStripMenuItem();
                pItem.Click += (s, e) => LoadProfileToMouseAsync(slot, true);
                _trayProfileItems[i] = pItem;
                _trayProfilesMenu.DropDownItems.Add(pItem);
            }
            _trayMenu.Items.Add(_trayProfilesMenu);
            RefreshProfileUiList();

            _trayMenu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Sair");
            exitItem.Click += (s, e) =>
            {
                _reallyExit = true;
                Close();
            };
            _trayMenu.Items.Add(exitItem);

            _currentTrayIcon = TrayIconRenderer.CreateBatteryIcon(-1, false, false, _settings.LowBatteryThreshold);
            Icon = _currentTrayIcon;

            _tray = new NotifyIcon
            {
                Icon = _currentTrayIcon,
                Text = "Redragon M917-PRO — Verificando...",
                ContextMenuStrip = _trayMenu,
                Visible = true
            };
            _tray.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) RestoreFromTray();
            };
            _tray.BalloonTipClicked += (s, e) => RestoreFromTray();
        }

        private void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            if (!_hasLoadedConfig) RefreshAllAsync(false);
        }

        #region UI Builder
        private void BuildUi()
        {
            // Header
            var header = new Panel
            {
                Location = new Point(16, 14),
                Size = new Size(672, 74),
                BackColor = BgCard
            };
            PaintBorder(header, BorderSubtle);

            var accentBar = new Panel { Location = new Point(0, 0), Size = new Size(4, 74), BackColor = AccentRed };
            header.Controls.Add(accentBar);

            var lblTitle = new Label
            {
                Text = "REDRAGON M917-PRO",
                Location = new Point(16, 11),
                AutoSize = true,
                Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                ForeColor = TextPrimary
            };
            var lblSub = new Label
            {
                Text = "St4r Pro V2  •  CompX CX52850  •  PAW3395",
                Location = new Point(17, 40),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextMuted
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);

            _lblConnBadge = new Label
            {
                Text = "CONECTANDO...",
                Location = new Point(350, 14),
                Size = new Size(118, 22),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                BackColor = BgInput,
                ForeColor = TextMuted
            };
            header.Controls.Add(_lblConnBadge);

            _lblBatteryText = new Label
            {
                Text = "--%",
                Location = new Point(350, 40),
                Size = new Size(195, 22),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary
            };
            header.Controls.Add(_lblBatteryText);

            _pnlBatteryTrack = new Panel
            {
                Location = new Point(474, 19),
                Size = new Size(76, 12),
                BackColor = BgInput
            };
            _pnlBatteryFill = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(0, 12),
                BackColor = GreenOk
            };
            _pnlBatteryTrack.Controls.Add(_pnlBatteryFill);
            header.Controls.Add(_pnlBatteryTrack);

            _btnRefresh = MakeButton("Atualizar", new Point(564, 20), new Size(94, 34), false);
            _btnRefresh.Click += (s, e) => RefreshAllAsync(false);
            header.Controls.Add(_btnRefresh);

            Controls.Add(header);

            // Profile Bar
            var profileBar = new Panel
            {
                Location = new Point(16, 96),
                Size = new Size(672, 42),
                BackColor = BgCard
            };
            PaintBorder(profileBar, BorderSubtle);

            profileBar.Controls.Add(new Label
            {
                Text = "PERFIL:",
                Location = new Point(14, 12),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = TextMuted
            });

            _cmbProfile = MakeCombo(new Point(74, 8), new Size(216, 26));
            _cmbProfile.SelectedIndexChanged += (s, e) =>
            {
                if (!_updatingUi && _cmbProfile.SelectedIndex >= 0)
                {
                    _settings.SelectedProfile = _cmbProfile.SelectedIndex;
                    _settings.Save();
                    UpdateProfileButtonsState();
                }
            };
            profileBar.Controls.Add(_cmbProfile);

            _btnLoadProfile = MakeButton("Carregar no Mouse", new Point(300, 7), new Size(134, 28), false);
            _btnLoadProfile.Click += (s, e) => LoadProfileToMouseAsync(_cmbProfile.SelectedIndex, false);
            profileBar.Controls.Add(_btnLoadProfile);

            _btnSaveProfile = MakeButton("Salvar Perfil", new Point(442, 7), new Size(112, 28), false);
            _btnSaveProfile.Click += (s, e) => SaveCurrentToProfile(_cmbProfile.SelectedIndex);
            profileBar.Controls.Add(_btnSaveProfile);

            _btnRenameProfile = MakeButton("Renomear", new Point(562, 7), new Size(96, 28), false);
            _btnRenameProfile.Click += (s, e) => RenameSelectedProfile();
            profileBar.Controls.Add(_btnRenameProfile);

            Controls.Add(profileBar);

            // Navigation tabs
            string[] tabNames = new[] { "DPI & Cores", "Desempenho", "LED & Botões", "Bandeja & Alertas" };
            _navButtons = new Button[tabNames.Length];
            int navX = 16;
            for (int i = 0; i < tabNames.Length; i++)
            {
                int idx = i;
                var btn = new Button
                {
                    Text = tabNames[i],
                    Location = new Point(navX, 148),
                    Size = new Size(165, 34),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.Click += (s, e) => SwitchPage(idx);
                _navButtons[i] = btn;
                Controls.Add(btn);
                navX += 169;
            }

            // Pages container
            _pages = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                _pages[i] = new Panel
                {
                    Location = new Point(16, 190),
                    Size = new Size(672, 366),
                    BackColor = BgCard,
                    Visible = (i == 0)
                };
                PaintBorder(_pages[i], BorderSubtle);
                Controls.Add(_pages[i]);
            }

            BuildDpiPage(_pages[0]);
            BuildPerfPage(_pages[1]);
            BuildLedButtonsPage(_pages[2]);
            BuildTrayPage(_pages[3]);

            // Footer
            _lblStatus = new Label
            {
                Text = "Pronto.",
                Location = new Point(18, 572),
                Size = new Size(470, 32),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 9f)
            };
            Controls.Add(_lblStatus);

            _btnApply = MakeButton("Aplicar no Mouse", new Point(512, 568), new Size(176, 38), true);
            _btnApply.Click += (s, e) => ApplyToMouseAsync();
            Controls.Add(_btnApply);

            SwitchPage(0);
        }

        private void BuildDpiPage(Panel p)
        {
            p.Controls.Add(MakeSectionLabel("Estágios de DPI (Sensor PAW3395: 50 a 26.000 DPI)", 16, 14));

            p.Controls.Add(new Label
            {
                Text = "Quantidade de estágios ativos:",
                Location = new Point(380, 16),
                AutoSize = true,
                ForeColor = TextMuted
            });
            _cmbDpiCount = MakeCombo(new Point(575, 12), new Size(76, 26));
            for (int i = 1; i <= 8; i++) _cmbDpiCount.Items.Add(i.ToString());
            _cmbDpiCount.SelectedIndex = 4;
            _cmbDpiCount.SelectedIndexChanged += (s, e) => UpdateStageRowStates();
            p.Controls.Add(_cmbDpiCount);

            int y = 48;
            for (int i = 0; i < 8; i++)
            {
                int idx = i;
                var row = new Panel
                {
                    Location = new Point(16, y),
                    Size = new Size(640, 36),
                    BackColor = BgInput
                };
                _stageRows[i] = row;

                var rb = new RadioButton
                {
                    Text = "Estágio " + (i + 1),
                    Location = new Point(12, 7),
                    Size = new Size(92, 22),
                    ForeColor = TextPrimary,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
                };
                rb.CheckedChanged += (s, e) =>
                {
                    if (!_updatingUi && rb.Checked)
                    {
                        for (int j = 0; j < 8; j++)
                            if (j != idx) _rbStage[j].Checked = false;
                    }
                };
                _rbStage[i] = rb;
                row.Controls.Add(rb);

                var lblDpi = new Label
                {
                    Text = "DPI:",
                    Location = new Point(135, 9),
                    AutoSize = true,
                    ForeColor = TextMuted
                };
                row.Controls.Add(lblDpi);

                var num = new NumericUpDown
                {
                    Location = new Point(172, 6),
                    Size = new Size(100, 24),
                    Minimum = 50,
                    Maximum = 26000,
                    Increment = 50,
                    Value = 1000,
                    BackColor = BgCard,
                    ForeColor = TextPrimary,
                    BorderStyle = BorderStyle.FixedSingle
                };
                _numDpi[i] = num;
                row.Controls.Add(num);

                var lblHint = new Label
                {
                    Text = "(múltiplos de 50)",
                    Location = new Point(282, 9),
                    AutoSize = true,
                    ForeColor = TextMuted,
                    Font = new Font("Segoe UI", 8.5f)
                };
                row.Controls.Add(lblHint);

                var lblCor = new Label
                {
                    Text = "Cor LED:",
                    Location = new Point(468, 9),
                    AutoSize = true,
                    ForeColor = TextMuted
                };
                row.Controls.Add(lblCor);

                _stageColors[i] = Color.Red;
                var btnCol = new Button
                {
                    Location = new Point(530, 6),
                    Size = new Size(94, 24),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.Red,
                    Text = "",
                    Cursor = Cursors.Hand
                };
                btnCol.FlatAppearance.BorderColor = Color.White;
                btnCol.FlatAppearance.BorderSize = 1;
                btnCol.Click += (s, e) =>
                {
                    using (var cd = new ColorDialog { Color = _stageColors[idx], FullOpen = true })
                    {
                        if (cd.ShowDialog(this) == DialogResult.OK)
                        {
                            _stageColors[idx] = cd.Color;
                            btnCol.BackColor = cd.Color;
                        }
                    }
                };
                _btnColor[i] = btnCol;
                row.Controls.Add(btnCol);

                p.Controls.Add(row);
                y += 39;
            }
        }

        private void BuildPerfPage(Panel p)
        {
            p.Controls.Add(MakeSectionLabel("Ajustes do Sensor PAW3395 & Energia", 16, 16));

            int y = 56;
            p.Controls.Add(MakeFieldLabel("Taxa de Polling (Hz):", 24, y + 4));
            _cmbPolling = MakeCombo(new Point(240, y), new Size(180, 28));
            _cmbPolling.Items.AddRange(new object[] { "125 Hz", "250 Hz", "500 Hz", "1000 Hz" });
            _cmbPolling.SelectedIndex = 3;
            p.Controls.Add(_cmbPolling);

            y += 46;
            p.Controls.Add(MakeFieldLabel("LOD (Altura de Levantamento):", 24, y + 4));
            _cmbLod = MakeCombo(new Point(240, y), new Size(180, 28));
            _cmbLod.Items.AddRange(new object[] { "1 mm (Baixo)", "2 mm (Alto)" });
            _cmbLod.SelectedIndex = 0;
            p.Controls.Add(_cmbLod);

            y += 46;
            p.Controls.Add(MakeFieldLabel("Tempo de Debounce (ms):", 24, y + 4));
            _numDebounce = new NumericUpDown
            {
                Location = new Point(240, y),
                Size = new Size(90, 26),
                Minimum = 0,
                Maximum = 20,
                Value = 8,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numDebounce);
            p.Controls.Add(new Label
            {
                Text = "Menor = clique mais rápido; maior = evita clique duplo",
                Location = new Point(342, y + 4),
                AutoSize = true,
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f)
            });

            y += 46;
            p.Controls.Add(MakeFieldLabel("Tempo de Repouso (Auto-Sleep):", 24, y + 4));
            _cmbSleep = MakeCombo(new Point(240, y), new Size(180, 28));
            foreach (var lbl in SleepOptionLabels) _cmbSleep.Items.Add(lbl);
            _cmbSleep.SelectedIndex = 4; // 3 min
            p.Controls.Add(_cmbSleep);

            y += 56;
            _chkMotionSync = MakeCheck("Motion Sync (sincroniza leitura do sensor com o polling USB)", 24, y);
            p.Controls.Add(_chkMotionSync);

            y += 34;
            _chkAngleSnap = MakeCheck("Angle Snapping (suaviza linhas retas no cursor)", 24, y);
            p.Controls.Add(_chkAngleSnap);

            y += 34;
            _chkRipple = MakeCheck("Ripple Control (reduz micro-tremor em DPI muito alto)", 24, y);
            p.Controls.Add(_chkRipple);
        }

        private void BuildLedButtonsPage(Panel p)
        {
            p.Controls.Add(MakeSectionLabel("LED Indicador de DPI", 16, 14));

            _chkLedEnable = MakeCheck("Ativar LED do DPI", 24, 44);
            p.Controls.Add(_chkLedEnable);

            p.Controls.Add(MakeFieldLabel("Modo:", 200, 46));
            _cmbLedMode = MakeCombo(new Point(252, 42), new Size(130, 26));
            _cmbLedMode.Items.AddRange(new object[] { "Desligado", "Fixo", "Respiração" });
            _cmbLedMode.SelectedIndex = 2;
            p.Controls.Add(_cmbLedMode);

            p.Controls.Add(MakeFieldLabel("Velocidade:", 410, 46));
            _cmbLedSpeed = MakeCombo(new Point(492, 42), new Size(90, 26));
            for (int i = 1; i <= 5; i++) _cmbLedSpeed.Items.Add(i.ToString());
            _cmbLedSpeed.SelectedIndex = 2;
            p.Controls.Add(_cmbLedSpeed);

            p.Controls.Add(MakeFieldLabel("Brilho:", 24, 82));
            _trkLedBright = new TrackBar
            {
                Location = new Point(82, 76),
                Size = new Size(260, 32),
                Minimum = 16,
                Maximum = 255,
                Value = 128,
                TickFrequency = 32,
                BackColor = BgCard
            };
            _lblLedBrightVal = new Label
            {
                Text = "50%",
                Location = new Point(350, 82),
                AutoSize = true,
                ForeColor = TextPrimary
            };
            _trkLedBright.ValueChanged += (s, e) =>
            {
                _lblLedBrightVal.Text = ((int)Math.Round(_trkLedBright.Value * 100.0 / 255.0)) + "%";
            };
            p.Controls.Add(_trkLedBright);
            p.Controls.Add(_lblLedBrightVal);

            // Divider
            p.Controls.Add(new Panel { Location = new Point(16, 122), Size = new Size(640, 1), BackColor = BorderSubtle });

            p.Controls.Add(MakeSectionLabel("Remapeamento dos Botões", 16, 134));
            string[] btnLabels = new[]
            {
                "Botão 1 — Esquerdo:",
                "Botão 2 — Direito:",
                "Botão 3 — Meio (Scroll):",
                "Botão 4 — Lateral Traseiro:",
                "Botão 5 — Lateral Frontal:",
                "Botão 6 — Botão DPI:"
            };

            int by = 168;
            for (int i = 0; i < 6; i++)
            {
                int col = i % 2;
                int row = i / 2;
                int x = (col == 0) ? 24 : 352;
                int ry = by + row * 60;

                p.Controls.Add(new Label
                {
                    Text = btnLabels[i],
                    Location = new Point(x, ry),
                    AutoSize = true,
                    ForeColor = TextMuted
                });
                var cb = MakeCombo(new Point(x, ry + 22), new Size(290, 26));
                foreach (var act in StandardActions) cb.Items.Add(act);
                cb.SelectedIndex = i;
                _cmbButtons[i] = cb;
                p.Controls.Add(cb);
            }
        }

        private void BuildTrayPage(Panel p)
        {
            p.Controls.Add(MakeSectionLabel("Monitoramento na Barra de Tarefas & Alertas", 16, 16));

            int y = 54;
            p.Controls.Add(MakeFieldLabel("Atualizar bateria automaticamente a cada:", 24, y + 4));
            _numPollSec = new NumericUpDown
            {
                Location = new Point(310, y),
                Size = new Size(76, 26),
                Minimum = 15,
                Maximum = 600,
                Value = 60,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numPollSec);
            p.Controls.Add(new Label { Text = "segundos", Location = new Point(394, y + 4), AutoSize = true, ForeColor = TextMuted });

            y += 44;
            _chkLowAlert = MakeCheck("Exibir balão de alerta quando a bateria estiver acabando", 24, y);
            p.Controls.Add(_chkLowAlert);

            y += 38;
            p.Controls.Add(MakeFieldLabel("Avisar quando atingir ou ficar abaixo de:", 48, y + 4));
            _numLowPct = new NumericUpDown
            {
                Location = new Point(310, y),
                Size = new Size(76, 26),
                Minimum = 5,
                Maximum = 50,
                Value = 20,
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            p.Controls.Add(_numLowPct);
            p.Controls.Add(new Label { Text = "%", Location = new Point(392, y + 4), AutoSize = true, ForeColor = TextMuted });

            var btnTestBalloon = MakeButton("Testar alerta agora", new Point(430, y - 3), new Size(150, 30), false);
            btnTestBalloon.Click += (s, e) =>
            {
                _tray.ShowBalloonTip(
                    5000,
                    "Redragon M917-PRO — Bateria baixa",
                    string.Format("Teste de notificação: bateria em {0}%. Conecte o cabo USB-C para recarregar.", (int)_numLowPct.Value),
                    ToolTipIcon.Warning
                );
            };
            p.Controls.Add(btnTestBalloon);

            y += 48;
            _chkMinToTray = MakeCheck("Minimizar para a bandeja ao clicar no X (use botão direito → Sair para encerrar)", 24, y);
            p.Controls.Add(_chkMinToTray);

            y += 34;
            _chkStartWin = MakeCheck("Iniciar automaticamente com o Windows (minimizado na bandeja)", 24, y);
            p.Controls.Add(_chkStartWin);

            y += 42;
            var btnSaveApp = MakeButton("Salvar Preferências do App", new Point(24, y), new Size(210, 32), false);
            btnSaveApp.Click += (s, e) => SaveAppSettingsFromUi();
            p.Controls.Add(btnSaveApp);

            // Backup section
            p.Controls.Add(new Panel { Location = new Point(16, y + 46), Size = new Size(640, 1), BackColor = BorderSubtle });

            _lblBackupStatus = new Label
            {
                Text = "Backup de fábrica da EEPROM: verificando...",
                Location = new Point(24, y + 58),
                Size = new Size(430, 34),
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f)
            };
            p.Controls.Add(_lblBackupStatus);

            var btnRestore = MakeButton("Restaurar Padrão", new Point(476, y + 56), new Size(168, 32), false);
            btnRestore.Click += (s, e) => RestoreFactoryBackupAsync();
            p.Controls.Add(btnRestore);
        }

        private void SwitchPage(int idx)
        {
            _activePage = idx;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = (i == idx);
                _navButtons[i].BackColor = (i == idx) ? AccentRed : BgCard;
                _navButtons[i].ForeColor = (i == idx) ? Color.White : TextMuted;
            }
        }

        private void UpdateStageRowStates()
        {
            int count = _cmbDpiCount.SelectedIndex + 1;
            int activeIdx = -1;
            for (int i = 0; i < 8; i++)
            {
                bool en = (i < count);
                _stageRows[i].Enabled = en;
                _stageRows[i].BackColor = en ? BgInput : Color.FromArgb(24, 25, 31);
                if (_rbStage[i].Checked) activeIdx = i;
            }
            if (activeIdx < 0 || activeIdx >= count)
            {
                _updatingUi = true;
                for (int i = 0; i < 8; i++) _rbStage[i].Checked = (i == 0);
                _updatingUi = false;
            }
        }

        private static Label MakeSectionLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = TextPrimary
            };
        }

        private static Label MakeFieldLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = TextPrimary
            };
        }

        private static CheckBox MakeCheck(string text, int x, int y)
        {
            return new CheckBox
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = TextPrimary,
                Cursor = Cursors.Hand
            };
        }

        private static ComboBox MakeCombo(Point loc, Size sz)
        {
            return new ComboBox
            {
                Location = loc,
                Size = sz,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = BgInput,
                ForeColor = TextPrimary
            };
        }

        private static Button MakeButton(string text, Point loc, Size sz, bool primary)
        {
            var b = new Button
            {
                Text = text,
                Location = loc,
                Size = sz,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? AccentRed : BgInput,
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = primary ? AccentRed : BorderSubtle;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = primary ? AccentRedHover : Color.FromArgb(48, 52, 66);
            return b;
        }

        private static void PaintBorder(Control c, Color color)
        {
            c.Paint += (s, e) =>
            {
                using (var pen = new Pen(color))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, c.Width - 1, c.Height - 1);
                }
            };
        }
        #endregion

        #region Data Binding & Settings
        private void LoadSettingsToUi()
        {
            _numPollSec.Value = _settings.PollIntervalSeconds;
            _chkLowAlert.Checked = _settings.LowBatteryAlertEnabled;
            _numLowPct.Value = _settings.LowBatteryThreshold;
            _chkMinToTray.Checked = _settings.MinimizeToTrayOnClose;
            _chkStartWin.Checked = AppSettings.GetStartWithWindows();
            UpdateBackupLabel();
            RefreshProfileUiList();
        }

        private void RefreshProfileUiList()
        {
            _updatingUi = true;
            try
            {
                int sel = Math.Max(0, Math.Min(2, _settings.SelectedProfile));
                if (_cmbProfile != null)
                {
                    _cmbProfile.Items.Clear();
                    for (int i = 0; i < 3; i++)
                    {
                        bool saved = AppSettings.HasProfile(i);
                        string label = string.Format("{0}  {1}", _settings.ProfileNames[i], saved ? "(salvo)" : "(vazio)");
                        _cmbProfile.Items.Add(label);
                    }
                    _cmbProfile.SelectedIndex = sel;
                }

                for (int i = 0; i < 3; i++)
                {
                    if (_trayProfileItems[i] != null)
                    {
                        bool saved = AppSettings.HasProfile(i);
                        _trayProfileItems[i].Text = _settings.ProfileNames[i] + (saved ? "" : " (vazio)");
                        _trayProfileItems[i].Enabled = saved;
                        _trayProfileItems[i].Checked = (saved && i == sel);
                    }
                }
                UpdateProfileButtonsState();
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void UpdateProfileButtonsState()
        {
            if (_cmbProfile == null || _btnLoadProfile == null) return;
            int slot = _cmbProfile.SelectedIndex;
            _btnLoadProfile.Enabled = (slot >= 0 && AppSettings.HasProfile(slot));
        }

        private void SaveCurrentToProfile(int slot)
        {
            if (slot < 0 || slot > 2) return;
            if (!_hasLoadedConfig)
            {
                SetStatus("Aguarde carregar o mouse antes de salvar um perfil.", AmberWarn);
                return;
            }

            var uiCfg = BuildConfigFromUi();
            byte[] eeprom = HidMouse.BuildEeprom(uiCfg);
            try
            {
                AppSettings.SaveProfileBytes(slot, eeprom);
                _settings.SelectedProfile = slot;
                _settings.Save();
                RefreshProfileUiList();
                SetStatus(string.Format("Configurações atuais salvas em \"{0}\"!", _settings.ProfileNames[slot]), GreenOk);
            }
            catch (Exception ex)
            {
                SetStatus("Erro ao salvar perfil: " + ex.Message, AccentRed);
            }
        }

        private void RenameSelectedProfile()
        {
            int slot = _cmbProfile.SelectedIndex;
            if (slot < 0 || slot > 2) return;

            using (var dlg = new Form())
            {
                dlg.Text = "Renomear Perfil";
                dlg.Size = new Size(340, 145);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = BgCard;
                dlg.ForeColor = TextPrimary;
                dlg.Font = new Font("Segoe UI", 9.5f);

                var lbl = new Label { Text = "Novo nome para o slot " + (slot + 1) + ":", Location = new Point(14, 14), AutoSize = true, ForeColor = TextMuted };
                var txt = new TextBox
                {
                    Text = _settings.ProfileNames[slot],
                    Location = new Point(14, 38),
                    Size = new Size(294, 24),
                    MaxLength = 24,
                    BackColor = BgInput,
                    ForeColor = TextPrimary,
                    BorderStyle = BorderStyle.FixedSingle
                };
                var btnOk = MakeButton("OK", new Point(148, 72), new Size(76, 28), true);
                btnOk.DialogResult = DialogResult.OK;
                var btnCancel = MakeButton("Cancelar", new Point(232, 72), new Size(76, 28), false);
                btnCancel.DialogResult = DialogResult.Cancel;

                dlg.Controls.AddRange(new Control[] { lbl, txt, btnOk, btnCancel });
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string name = txt.Text.Trim();
                    if (name.Length > 0)
                    {
                        _settings.ProfileNames[slot] = name;
                        _settings.Save();
                        RefreshProfileUiList();
                        SetStatus("Perfil renomeado para \"" + name + "\".", GreenOk);
                    }
                }
            }
        }

        private void LoadProfileToMouseAsync(int slot, bool fromTray)
        {
            if (slot < 0 || slot > 2) return;
            byte[] target = AppSettings.LoadProfileBytes(slot);
            if (target == null)
            {
                SetStatus("Esse perfil ainda está vazio.", AmberWarn);
                return;
            }

            string profName = _settings.ProfileNames[slot];
            _btnApply.Enabled = false;
            _btnLoadProfile.Enabled = false;
            SetStatus(string.Format("Carregando \"{0}\" no mouse...", profName), TextMuted);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                // Read current EEPROM if we haven't yet, so diff-write is always accurate
                byte[] baseEeprom = _hasLoadedConfig ? _config.RawEeprom : null;
                if (baseEeprom == null)
                {
                    ConnectionMode m0;
                    string e0;
                    var cur = HidMouse.ReadConfig(out m0, out e0);
                    if (cur != null) baseEeprom = cur.RawEeprom;
                }

                int blocks;
                string err;
                bool ok = HidMouse.WriteConfigDiff(baseEeprom, target, out blocks, out err);

                MouseConfig verifyCfg = null;
                if (ok)
                {
                    Thread.Sleep(40);
                    ConnectionMode m1;
                    string e1;
                    verifyCfg = HidMouse.ReadConfig(out m1, out e1);
                }

                SafeUi(() =>
                {
                    _btnApply.Enabled = true;
                    _settings.SelectedProfile = slot;
                    _settings.Save();
                    RefreshProfileUiList();

                    if (!ok)
                    {
                        SetStatus(err ?? "Falha ao carregar perfil no mouse.", AccentRed);
                        if (fromTray)
                            _tray.ShowBalloonTip(4000, "Redragon M917-PRO", err ?? "Mouse em repouso ou desconectado.", ToolTipIcon.Warning);
                        return;
                    }

                    if (verifyCfg != null)
                    {
                        _config = verifyCfg;
                        _hasLoadedConfig = true;
                        LoadConfigToUi(verifyCfg);
                    }
                    else
                    {
                        _config = HidMouse.ParseEeprom(target);
                        _hasLoadedConfig = true;
                        LoadConfigToUi(_config);
                    }

                    string msg = string.Format("Perfil \"{0}\" aplicado no mouse!", profName);
                    SetStatus(msg, GreenOk);
                    if (fromTray)
                        _tray.ShowBalloonTip(3500, "Redragon M917-PRO", msg, ToolTipIcon.Info);
                });
            });
        }

        private void UpdateBackupLabel()
        {
            if (File.Exists(AppSettings.FactoryBackupPath))
                _lblBackupStatus.Text = "Backup de fábrica salvo em:\n" + AppSettings.FactoryBackupPath;
            else
                _lblBackupStatus.Text = "Backup de fábrica será salvo automaticamente na primeira leitura.";
        }

        private void SaveAppSettingsFromUi()
        {
            _settings.PollIntervalSeconds = (int)_numPollSec.Value;
            _settings.LowBatteryAlertEnabled = _chkLowAlert.Checked;
            _settings.LowBatteryThreshold = (int)_numLowPct.Value;
            _settings.MinimizeToTrayOnClose = _chkMinToTray.Checked;
            _settings.Save();

            AppSettings.SetStartWithWindows(_chkStartWin.Checked, Application.ExecutablePath);
            _pollTimer.Interval = _settings.PollIntervalSeconds * 1000;
            _lowAlertSent = false;
            _criticalAlertSent = false;

            SetStatus("Preferências do aplicativo salvas.", GreenOk);
        }

        private void LoadConfigToUi(MouseConfig cfg)
        {
            _updatingUi = true;
            try
            {
                _cmbDpiCount.SelectedIndex = Math.Max(0, Math.Min(7, cfg.DpiCount - 1));
                for (int i = 0; i < 8; i++)
                {
                    _rbStage[i].Checked = (i == cfg.ActiveDpiIndex);
                    int dpi = Math.Max(50, Math.Min(26000, (cfg.Stages[i].DpiX / 50) * 50));
                    _numDpi[i].Value = dpi;
                    _stageColors[i] = cfg.Stages[i].Color;
                    _btnColor[i].BackColor = cfg.Stages[i].Color;
                }
                UpdateStageRowStates();

                if (cfg.PollingRateHz == 125) _cmbPolling.SelectedIndex = 0;
                else if (cfg.PollingRateHz == 250) _cmbPolling.SelectedIndex = 1;
                else if (cfg.PollingRateHz == 500) _cmbPolling.SelectedIndex = 2;
                else _cmbPolling.SelectedIndex = 3;

                _cmbLod.SelectedIndex = (cfg.LodMm == 2) ? 1 : 0;
                _numDebounce.Value = Math.Max(0, Math.Min(20, cfg.DebounceMs));

                int bestSleepIdx = 4;
                int bestDiff = int.MaxValue;
                for (int i = 0; i < SleepOptionsSec.Length; i++)
                {
                    int d = Math.Abs(SleepOptionsSec[i] - cfg.SleepSeconds);
                    if (d < bestDiff) { bestDiff = d; bestSleepIdx = i; }
                }
                _cmbSleep.SelectedIndex = bestSleepIdx;

                _chkMotionSync.Checked = cfg.MotionSync;
                _chkAngleSnap.Checked = cfg.AngleSnapping;
                _chkRipple.Checked = cfg.RippleControl;

                _chkLedEnable.Checked = cfg.DpiLedEnabled;
                _cmbLedMode.SelectedIndex = Math.Max(0, Math.Min(2, cfg.DpiLedMode));
                _trkLedBright.Value = Math.Max(16, Math.Min(255, cfg.DpiLedBrightness));
                _cmbLedSpeed.SelectedIndex = Math.Max(0, Math.Min(4, cfg.DpiLedSpeed - 1));

                for (int i = 0; i < 6; i++)
                {
                    var m = cfg.Buttons[i];
                    int found = -1;
                    for (int j = 0; j < StandardActions.Length; j++)
                    {
                        if (StandardActions[j].Map.SameAs(m)) { found = j; break; }
                    }
                    if (found >= 0)
                    {
                        // Remove any custom item previously added
                        while (_cmbButtons[i].Items.Count > StandardActions.Length)
                            _cmbButtons[i].Items.RemoveAt(_cmbButtons[i].Items.Count - 1);
                        _cmbButtons[i].SelectedIndex = found;
                    }
                    else
                    {
                        while (_cmbButtons[i].Items.Count > StandardActions.Length)
                            _cmbButtons[i].Items.RemoveAt(_cmbButtons[i].Items.Count - 1);
                        _cmbButtons[i].Items.Add(new ButtonOption
                        {
                            Label = string.Format("Personalizado ({0:X2} {1:X2} {2:X2})", m.Type, m.Param1, m.Param2),
                            Map = m.Clone()
                        });
                        _cmbButtons[i].SelectedIndex = _cmbButtons[i].Items.Count - 1;
                    }
                }
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private MouseConfig BuildConfigFromUi()
        {
            var cfg = new MouseConfig();
            Array.Copy(_config.RawEeprom, cfg.RawEeprom, cfg.RawEeprom.Length);
            for (int i = 0; i < _config.Buttons.Length; i++)
                cfg.Buttons[i] = _config.Buttons[i].Clone();

            cfg.DpiCount = _cmbDpiCount.SelectedIndex + 1;
            cfg.ActiveDpiIndex = 0;
            for (int i = 0; i < cfg.DpiCount; i++)
                if (_rbStage[i].Checked) cfg.ActiveDpiIndex = i;

            for (int i = 0; i < 8; i++)
            {
                int dpi = ((int)_numDpi[i].Value / 50) * 50;
                cfg.Stages[i] = new DpiStage { DpiX = dpi, DpiY = dpi, Color = _stageColors[i] };
            }

            int[] rates = new[] { 125, 250, 500, 1000 };
            cfg.PollingRateHz = rates[Math.Max(0, Math.Min(3, _cmbPolling.SelectedIndex))];
            cfg.LodMm = (_cmbLod.SelectedIndex == 1) ? 2 : 1;
            cfg.DebounceMs = (int)_numDebounce.Value;
            cfg.SleepSeconds = SleepOptionsSec[Math.Max(0, Math.Min(SleepOptionsSec.Length - 1, _cmbSleep.SelectedIndex))];
            cfg.MotionSync = _chkMotionSync.Checked;
            cfg.AngleSnapping = _chkAngleSnap.Checked;
            cfg.RippleControl = _chkRipple.Checked;

            cfg.DpiLedEnabled = _chkLedEnable.Checked;
            cfg.DpiLedMode = Math.Max(0, Math.Min(2, _cmbLedMode.SelectedIndex));
            cfg.DpiLedBrightness = _trkLedBright.Value;
            cfg.DpiLedSpeed = _cmbLedSpeed.SelectedIndex + 1;

            for (int i = 0; i < 6; i++)
            {
                var opt = _cmbButtons[i].SelectedItem as ButtonOption;
                if (opt != null) cfg.Buttons[i] = opt.Map.Clone();
            }

            return cfg;
        }
        #endregion

        #region Async Mouse Operations & Tray Alerts
        private void RefreshAllAsync(bool silent)
        {
            _btnRefresh.Enabled = false;
            if (!silent) SetStatus("Lendo configurações e bateria do mouse...", TextMuted);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                var bat = HidMouse.QueryBattery();
                ConnectionMode mode;
                string err;
                var cfg = HidMouse.ReadConfig(out mode, out err);

                if (cfg != null && !File.Exists(AppSettings.FactoryBackupPath))
                {
                    try { File.WriteAllBytes(AppSettings.FactoryBackupPath, cfg.RawEeprom); } catch { }
                }

                SafeUi(() =>
                {
                    _btnRefresh.Enabled = true;
                    UpdateBatteryUiAndTray(bat, false);
                    UpdateBackupLabel();

                    if (cfg != null)
                    {
                        _config = cfg;
                        _hasLoadedConfig = true;
                        LoadConfigToUi(cfg);
                        _pollTimer.Interval = _settings.PollIntervalSeconds * 1000;
                        SetStatus("Configurações carregadas do mouse com sucesso.", GreenOk);
                    }
                    else
                    {
                        // Poll every 5s while waiting for mouse to wake up on first launch
                        _pollTimer.Interval = 5000;
                        if (!silent)
                            SetStatus(err ?? "Mouse não encontrado.", AmberWarn);
                        else if (bat.Mode == ConnectionMode.Wireless24G && !bat.Online)
                            SetStatus("Mouse em repouso (2.4 GHz). Mexa o mouse para sincronizar automaticamente...", AmberWarn);
                    }
                });
            });
        }

        private void PollBatteryAsync(bool userTriggered)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var bat = HidMouse.QueryBattery();
                SafeUi(() => UpdateBatteryUiAndTray(bat, userTriggered));
            });
        }

        private void UpdateBatteryUiAndTray(BatteryInfo bat, bool showStatusMsg)
        {
            string modeLabel;
            Color badgeColor;

            if (bat.Mode == ConnectionMode.Wired)
            {
                modeLabel = "CABO USB";
                badgeColor = CyanCharge;
            }
            else if (bat.Mode == ConnectionMode.Wireless24G)
            {
                modeLabel = bat.Online ? "2.4 GHz" : "REPOUSO";
                badgeColor = bat.Online ? GreenOk : AmberWarn;
            }
            else
            {
                modeLabel = "DESCONECTADO";
                badgeColor = Color.FromArgb(120, 125, 138);
            }

            _lblConnBadge.Text = modeLabel;
            _lblConnBadge.ForeColor = badgeColor;

            int displayPct = bat.Online && bat.Percent >= 0 ? bat.Percent : _lastKnownBattery;
            if (bat.Online && bat.Percent >= 0) _lastKnownBattery = bat.Percent;

            // Update header battery bar
            if (bat.Online && bat.Percent >= 0)
            {
                string volt = bat.VoltageMv > 0 ? string.Format(" ({0:0.00}V)", bat.VoltageMv / 1000.0) : "";
                string chg = bat.Charging ? " ⚡" : "";
                _lblBatteryText.Text = string.Format("Bateria: {0}%{1}{2}", bat.Percent, volt, chg);
                _pnlBatteryFill.Width = Math.Max(2, (int)Math.Round(_pnlBatteryTrack.Width * (bat.Percent / 100.0)));
                _pnlBatteryFill.BackColor = bat.Charging ? CyanCharge :
                    (bat.Percent <= _settings.LowBatteryThreshold ? AccentRed : (bat.Percent <= 45 ? AmberWarn : GreenOk));
            }
            else if (bat.Mode == ConnectionMode.Wireless24G && !bat.Online)
            {
                _lblBatteryText.Text = displayPct >= 0
                    ? string.Format("Em repouso (última: {0}%)", displayPct)
                    : "Em repouso (2.4 GHz)";
                _pnlBatteryFill.Width = displayPct >= 0 ? (int)Math.Round(_pnlBatteryTrack.Width * (displayPct / 100.0)) : 0;
                _pnlBatteryFill.BackColor = Color.FromArgb(120, 125, 138);
            }
            else
            {
                _lblBatteryText.Text = "Mouse não conectado";
                _pnlBatteryFill.Width = 0;
            }

            // Update tray icon (dispose previous safely)
            var oldIcon = _currentTrayIcon;
            _currentTrayIcon = TrayIconRenderer.CreateBatteryIcon(displayPct, bat.Online, bat.Charging, _settings.LowBatteryThreshold);
            _tray.Icon = _currentTrayIcon;
            Icon = _currentTrayIcon;
            if (oldIcon != null) oldIcon.Dispose();

            // Tray tooltip (strictly <= 63 chars for WinForms NotifyIcon)
            string tip;
            if (bat.Online && bat.Percent >= 0)
            {
                string v = bat.VoltageMv > 0 ? string.Format(" {0:0.00}V", bat.VoltageMv / 1000.0) : "";
                string c = bat.Charging ? " Carreg." : "";
                tip = string.Format("M917-PRO: {0}%{1}{2} ({3})", bat.Percent, v, c, modeLabel);
            }
            else if (bat.Mode == ConnectionMode.Wireless24G)
            {
                tip = displayPct >= 0
                    ? string.Format("M917-PRO: Repouso (última {0}%)", displayPct)
                    : "M917-PRO: Em repouso (2.4 GHz)";
            }
            else
            {
                tip = "M917-PRO: Desconectado";
            }
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _tray.Text = tip;
            _trayStatusItem.Text = tip;

            if (showStatusMsg)
                SetStatus("Bateria atualizada: " + tip, TextPrimary);

            // Low battery balloon alert logic (fires once per discharge cycle)
            if (bat.Online && bat.Percent >= 0)
            {
                if (bat.Charging || bat.Percent > _settings.LowBatteryThreshold + 5)
                {
                    _lowAlertSent = false;
                    _criticalAlertSent = false;
                }
                else if (_settings.LowBatteryAlertEnabled && !bat.Charging)
                {
                    if (bat.Percent <= 10 && !_criticalAlertSent)
                    {
                        _criticalAlertSent = true;
                        _lowAlertSent = true;
                        _tray.ShowBalloonTip(
                            8000,
                            "Redragon M917-PRO — Bateria crítica!",
                            string.Format("Restam apenas {0}% de bateria. Conecte o cabo USB-C agora.", bat.Percent),
                            ToolTipIcon.Warning
                        );
                    }
                    else if (bat.Percent <= _settings.LowBatteryThreshold && !_lowAlertSent)
                    {
                        _lowAlertSent = true;
                        _tray.ShowBalloonTip(
                            7000,
                            "Redragon M917-PRO — Bateria baixa",
                            string.Format("A bateria do mouse está em {0}%. Considere conectar o cabo USB-C.", bat.Percent),
                            ToolTipIcon.Warning
                        );
                    }
                }
            }
        }

        private void ApplyToMouseAsync()
        {
            if (!_hasLoadedConfig)
            {
                SetStatus("Carregue as configurações do mouse antes de aplicar.", AmberWarn);
                return;
            }

            // Also save app settings if user tweaked them
            SaveAppSettingsFromUi();

            var newCfg = BuildConfigFromUi();
            byte[] newEeprom = HidMouse.BuildEeprom(newCfg);
            byte[] oldEeprom = _config.RawEeprom;

            _btnApply.Enabled = false;
            SetStatus("Gravando alterações na memória do mouse...", TextMuted);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                int blocks;
                string err;
                bool ok = HidMouse.WriteConfigDiff(oldEeprom, newEeprom, out blocks, out err);

                MouseConfig verifyCfg = null;
                ConnectionMode mode;
                string verr = null;
                if (ok)
                {
                    Thread.Sleep(40);
                    verifyCfg = HidMouse.ReadConfig(out mode, out verr);
                }

                SafeUi(() =>
                {
                    _btnApply.Enabled = true;
                    if (!ok)
                    {
                        SetStatus(err ?? "Falha ao gravar no mouse.", AccentRed);
                        return;
                    }

                    if (verifyCfg != null)
                    {
                        _config = verifyCfg;
                        LoadConfigToUi(verifyCfg);
                    }
                    else
                    {
                        Array.Copy(newEeprom, _config.RawEeprom, newEeprom.Length);
                    }

                    if (blocks == 0)
                        SetStatus("Nenhuma alteração no mouse era necessária.", TextMuted);
                    else
                        SetStatus(string.Format("Salvo e verificado no mouse ({0} bloco(s) gravados)!", blocks), GreenOk);
                });
            });
        }

        private void RestoreFactoryBackupAsync()
        {
            if (!File.Exists(AppSettings.FactoryBackupPath))
            {
                MessageBox.Show(this, "Nenhum backup de fábrica encontrado ainda.", "Redragon M917-PRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var res = MessageBox.Show(
                this,
                "Deseja restaurar a memória EEPROM do mouse para o backup original salvo na primeira leitura?",
                "Restaurar Padrão",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (res != DialogResult.Yes) return;

            byte[] factory = File.ReadAllBytes(AppSettings.FactoryBackupPath);
            _btnApply.Enabled = false;
            SetStatus("Restaurando backup original na memória do mouse...", TextMuted);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                int blocks;
                string err;
                bool ok = HidMouse.WriteConfigDiff(_config.RawEeprom, factory, out blocks, out err);
                ConnectionMode mode;
                string verr;
                var refreshed = ok ? HidMouse.ReadConfig(out mode, out verr) : null;

                SafeUi(() =>
                {
                    _btnApply.Enabled = true;
                    if (!ok)
                    {
                        SetStatus(err ?? "Falha ao restaurar backup.", AccentRed);
                        return;
                    }
                    if (refreshed != null)
                    {
                        _config = refreshed;
                        LoadConfigToUi(refreshed);
                    }
                    SetStatus("Backup de fábrica restaurado com sucesso!", GreenOk);
                });
            });
        }

        private void SetStatus(string text, Color color)
        {
            _lblStatus.Text = text;
            _lblStatus.ForeColor = color;
        }

        private void SafeUi(Action a)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(a);
                else a();
            }
            catch { }
        }
        #endregion
    }
}
