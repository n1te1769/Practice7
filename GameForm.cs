using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace Practice7
{
    public sealed class GameForm : Form
    {
        // ---------- Цвета ----------

        private static readonly Color BackgroundColor =
            Color.FromArgb(24, 31, 28);

        private static readonly Color PanelColor =
            Color.FromArgb(33, 44, 37);

        private static readonly Color ButtonColor =
            Color.FromArgb(57, 78, 62);

        private static readonly Color AccentColor =
            Color.FromArgb(242, 160, 56);

        // ---------- Описание улучшений ----------

        private sealed record Upgrade(
            string Id,
            string Name,
            string Description,
            double StartPrice,
            double PriceFactor,
            string Currency,
            Color IconColor);

        private readonly Upgrade[] upgrades =
        {
            new(
                "mike",
                "Микеланджело",
                "+1 пицца за клик",
                15,
                1.15,
                "pizza",
                Color.Orange),

            new(
                "raph",
                "Рафаэль",
                "+2 пиццы за клик и +2 урона",
                100,
                1.20,
                "pizza",
                Color.IndianRed),

            new(
                "don",
                "Донателло",
                "+1 пицца в секунду",
                50,
                1.18,
                "pizza",
                Color.MediumPurple),

            new(
                "leo",
                "Леонардо",
                "+10% к производству и +1 урон",
                500,
                1.25,
                "pizza",
                Color.CornflowerBlue),

            new(
                "oven",
                "Подземная печь",
                "+5 пиццы в секунду",
                250,
                1.22,
                "pizza",
                Color.SlateGray),

            new(
                "boost",
                "Мутагенный ускоритель",
                "Производство ×2 на 60 секунд",
                5,
                1.50,
                "mutagen",
                Color.LimeGreen),

            new(
                "super",
                "Сила супермутагена",
                "+10% к производству навсегда",
                1,
                1,
                "super",
                Color.DeepSkyBlue)
        };

        // ---------- Боссы ----------

        private sealed record Boss(
            string Name,
            double Health,
            int Reward);

        private readonly Boss[] bosses =
        {
    new("Разведчик клана Фут",       1000,    5),
    new("Боец клана Фут",            1800,    7),
    new("Элитный ниндзя",            3000,   10),
    new("Командир патруля",          4800,   14),

    new("Механический охотник",      7500,   19),
    new("Бакстер Стокман",          11000,   25),
    new("Мышеловочный титан",       15500,   32),
    new("Хромированный ниндзя",     21500,   41),

    new("Бибоп",                    29000,   52),
    new("Рокстеди",                 38500,   65),
    new("Крысиный король",          50000,   81),
    new("Лезерхед",                 64000,  100),

    new("Крэнг",                    81000,  125),
    new("Шреддер",                 102000,  155),
    new("Супер-Шреддер",            128000,  195),
    new("Ядро Технодрома",         160000,  250)
};

        // ---------- Сохранение ----------

        public sealed class SaveData
        {
            public int Version { get; set; } = 1;

            public double Pizza { get; set; }
            public double Mutagen { get; set; }
            public double SuperMutagen { get; set; }

            public double RunProduced { get; set; }
            public double LifetimeProduced { get; set; }

            public long Clicks { get; set; }

            public int DefeatedBosses { get; set; }
            public int OrdersCompleted { get; set; }
            public int Rebirths { get; set; }

            public Dictionary<string, int> Levels { get; set; } = new();

            public HashSet<string> Achievements { get; set; } = new();

            public bool SoundEnabled { get; set; } = true;

            public DateTime SavedAtUtc { get; set; } = DateTime.UtcNow;
            public DateTime BoostUntilUtc { get; set; } = DateTime.MinValue;

            public bool OrderActive { get; set; }
            public double OrderTarget { get; set; }
            public double OrderProgress { get; set; }
            public double OrderReward { get; set; }
            public DateTime OrderDeadlineUtc { get; set; }
        }

        private SaveData state = new();

        // Отдельное имя: не перезаписываем сохранение старой реализации.
        private readonly string savePath = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "CowabungaClicker",
            "save-example.json");

        private bool savingAllowed = true;

        // ---------- Элементы интерфейса ----------

        private readonly Label countersLabel = new();
        private readonly Label ratesLabel = new();
        private readonly Label statusLabel = new();

        private readonly Label orderLabel = new();
        private readonly Label bossLabel = new();
        private readonly Label rebirthLabel = new();
        private readonly Label achievementsLabel = new();

        private readonly ProgressBar orderProgress = new();
        private readonly ProgressBar bossProgress = new();

        private readonly Button pizzaButton = new();
        private readonly Button orderButton = new();
        private readonly Button startBossButton = new();
        private readonly Button attackButton = new();
        private readonly Button rebirthButton = new();

        private readonly CheckBox soundCheckBox = new();
        private readonly TabControl tabs = new();

        private readonly Dictionary<string, Button> upgradeButtons = new();

        private readonly List<Image> images = new();

        private Image? normalPizza;
        private Image? pressedPizza;

        // ---------- Таймер и время ----------

        private readonly System.Windows.Forms.Timer gameTimer = new()
        {
            Interval = 100
        };

        private DateTime lastUpdateUtc = DateTime.UtcNow;
        private DateTime lastAutosaveUtc = DateTime.UtcNow;

        // Текущий бой не сохраняется.
        private bool battleActive;
        private double bossHealth;
        private DateTime battleDeadlineUtc;

        // ---------- Звук ----------

        private MemoryStream? soundStream;
        private SoundPlayer? soundPlayer;

        private DateTime lastSoundUtc = DateTime.MinValue;

        // ---------- Расчёты ----------

        private int Level(string id)
        {
            return state.Levels.GetValueOrDefault(id);
        }

        private double Price(Upgrade upgrade)
        {
            return Math.Ceiling(
                upgrade.StartPrice *
                Math.Pow(upgrade.PriceFactor, Level(upgrade.Id)));
        }

        private double PermanentMultiplier =>
            1 + 0.1 * Level("leo") + 0.1 * Level("super");

        private double BasePassiveIncome =>
            (Level("don") + 5.0 * Level("oven")) *
            PermanentMultiplier;

        private bool BoostActive =>
            state.BoostUntilUtc > DateTime.UtcNow;

        private double ClickIncome =>
            (1 + Level("mike") + 2.0 * Level("raph")) *
            PermanentMultiplier *
            (BoostActive ? 2 : 1);

        private double PassiveIncome =>
            BasePassiveIncome * (BoostActive ? 2 : 1);

        private double AttackDamage =>
            1 + 2.0 * Level("raph") + Level("leo");

        private int RebirthReward =>
            (int)Math.Min(
                1_000_000_000,
                Math.Floor(
                    Math.Sqrt(state.RunProduced / 100_000.0)));

        private static string Number(double value)
        {
            return value.ToString(
                "#,0.##",
                CultureInfo.GetCultureInfo("ru-RU"));
        }

        // ==========================================================
        // КОНСТРУКТОР
        // ==========================================================

        public GameForm()
        {
            Text = "Cowabunga Clicker!";
            StartPosition = FormStartPosition.CenterScreen;

            ClientSize = new Size(1180, 780);
            MinimumSize = new Size(1000, 700);

            BackColor = BackgroundColor;
            ForeColor = Color.White;

            Font = new Font("Segoe UI", 10);
            AutoScaleMode = AutoScaleMode.Dpi;

            // Именно этот метод добавляет элементы на форму.
            BuildInterface();

            CreateClickSound();

            gameTimer.Tick += GameTimer_Tick;

            Render();
        }

        // ==========================================================
        // СОЗДАНИЕ ИНТЕРФЕЙСА
        // ==========================================================

        private void BuildInterface()
        {
            SuspendLayout();

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(12),
                BackColor = BackgroundColor
            };

            root.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100));

            root.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 58));

            root.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100));

            root.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 44));

            // Без Controls.Add(root) окно было бы пустым.
            Controls.Add(root);

            // Верхняя панель.

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false
            };

            toolbar.Controls.Add(
                MakeButton("Новая игра", NewGame_Click));

            toolbar.Controls.Add(
                MakeButton("Сохранить", Save_Click));

            toolbar.Controls.Add(
                MakeButton("Загрузить", Load_Click));

            toolbar.Controls.Add(
                MakeButton("Об игре", About_Click));

            root.Controls.Add(toolbar, 0, 0);

            // Основная область: слева пицца, справа вкладки.

            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1
            };

            body.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 40));

            body.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 60));

            body.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100));

            root.Controls.Add(body, 0, 1);

            // Левая область.

            var left = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(8)
            };

            left.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100));

            left.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 115));

            left.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100));

            left.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 100));

            left.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 60));

            body.Controls.Add(left, 0, 0);

            countersLabel.Dock = DockStyle.Fill;
            countersLabel.TextAlign = ContentAlignment.MiddleCenter;
            countersLabel.Font = new Font(
                "Segoe UI", 16, FontStyle.Bold);
            countersLabel.ForeColor = Color.White;

            left.Controls.Add(countersLabel, 0, 0);

            // Основная кнопка.

            ConfigureButton(pizzaButton);

            pizzaButton.Name = "pizzaButton";
            pizzaButton.Dock = DockStyle.Fill;
            pizzaButton.Text = "НАЖМИ НА ПИЦЦУ";
            pizzaButton.TextAlign = ContentAlignment.BottomCenter;
            pizzaButton.ImageAlign = ContentAlignment.MiddleCenter;
            pizzaButton.Padding = new Padding(8, 8, 8, 15);
            pizzaButton.BackColor = PanelColor;
            pizzaButton.AccessibleName = "Приготовить пиццу";

            normalPizza = CreatePizzaImage(250);
            pressedPizza = CreatePizzaImage(225);

            images.Add(normalPizza);
            images.Add(pressedPizza);

            pizzaButton.Image = normalPizza;

            pizzaButton.Click += Pizza_Click;

            pizzaButton.MouseDown += (_, _) =>
            {
                pizzaButton.Image = pressedPizza;
            };

            pizzaButton.MouseUp += (_, _) =>
            {
                pizzaButton.Image = normalPizza;
            };

            pizzaButton.MouseLeave += (_, _) =>
            {
                pizzaButton.Image = normalPizza;
            };

            left.Controls.Add(pizzaButton, 0, 1);

            ratesLabel.Dock = DockStyle.Fill;
            ratesLabel.TextAlign = ContentAlignment.MiddleCenter;
            ratesLabel.ForeColor = Color.White;
            ratesLabel.Font = new Font(
                "Segoe UI", 11, FontStyle.Bold);

            left.Controls.Add(ratesLabel, 0, 2);

            var hintLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.Silver,
                Text = "Готовь пиццу, улучшай команду\n" +
                       "и развивай подземную пиццерию!"
            };

            left.Controls.Add(hintLabel, 0, 3);

            // Правая область.

            tabs.Dock = DockStyle.Fill;
            tabs.Multiline = true;

            body.Controls.Add(tabs, 1, 0);

            var heroesPage = MakePage("Герои");
            var shopPage = MakePage("Магазин");

            foreach (Upgrade upgrade in upgrades)
            {
                Upgrade selectedUpgrade = upgrade;

                Button button = MakeButton(
                    "",
                    (_, _) => RunAction(
                        () => BuyUpgrade(selectedUpgrade),
                        save: true));

                button.Height = 115;
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.ImageAlign = ContentAlignment.MiddleLeft;
                button.TextImageRelation =
                    TextImageRelation.ImageBeforeText;

                button.Padding = new Padding(10);

                Image icon = CreateUpgradeIcon(
                    upgrade.Id,
                    upgrade.IconColor);

                images.Add(icon);
                button.Image = icon;

                upgradeButtons.Add(upgrade.Id, button);

                bool isHero =
                    upgrade.Id == "mike" ||
                    upgrade.Id == "raph" ||
                    upgrade.Id == "don" ||
                    upgrade.Id == "leo";

                AddToPage(isHero ? heroesPage : shopPage, button);
            }

            // Заказы.

            var ordersPage = MakePage("Заказы");

            ConfigureInfoLabel(orderLabel, 170);
            AddToPage(ordersPage, orderLabel);

            orderProgress.Height = 28;
            AddToPage(ordersPage, orderProgress);

            ConfigureButton(orderButton);
            orderButton.Text = "Принять заказ на 5 минут";
            orderButton.Click += Order_Click;

            AddToPage(ordersPage, orderButton);

            // Боссы.

            var bossesPage = MakePage("Боссы");

            ConfigureInfoLabel(bossLabel, 170);
            AddToPage(bossesPage, bossLabel);

            bossProgress.Height = 28;
            AddToPage(bossesPage, bossProgress);

            ConfigureButton(startBossButton);
            startBossButton.Text = "Начать бой — 25 секунд";
            startBossButton.Click += StartBoss_Click;

            AddToPage(bossesPage, startBossButton);

            ConfigureButton(attackButton);
            attackButton.Text = "АТАКОВАТЬ";
            attackButton.Height = 120;
            attackButton.BackColor = Color.FromArgb(130, 62, 54);
            attackButton.Font = new Font(
                "Segoe UI", 18, FontStyle.Bold);
            attackButton.Click += Attack_Click;

            AddToPage(bossesPage, attackButton);

            // Перерождение.

            var rebirthPage = MakePage("Перерождение");

            ConfigureInfoLabel(rebirthLabel, 310);
            AddToPage(rebirthPage, rebirthLabel);

            ConfigureButton(rebirthButton);
            rebirthButton.Text = "Совершить перерождение";
            rebirthButton.Click += Rebirth_Click;

            AddToPage(rebirthPage, rebirthButton);

            // Достижения.

            var achievementsPage = MakePage("Достижения");

            ConfigureInfoLabel(achievementsLabel, 590);
            AddToPage(achievementsPage, achievementsLabel);

            // Настройки.

            var settingsPage = MakePage("Настройки");

            soundCheckBox.Text = "Включить звуки";
            soundCheckBox.ForeColor = Color.White;
            soundCheckBox.Height = 45;

            soundCheckBox.CheckedChanged += (_, _) =>
            {
                state.SoundEnabled = soundCheckBox.Checked;
            };

            AddToPage(settingsPage, soundCheckBox);

            var settingsLabel = new Label();

            ConfigureInfoLabel(settingsLabel, 220);

            settingsLabel.Text =
                "Автосохранение: каждые 30 секунд.\n" +
                "Сохранение также выполняется после покупок " +
                "и важных событий.\n\n" +
                "Офлайн-доход: максимум за 3 часа.\n" +
                "Незавершённый бой после загрузки начинается заново.\n\n" +
                "Файл сохранения:\n" + savePath;

            AddToPage(settingsPage, settingsLabel);

            Button resetButton = MakeButton(
                "Удалить прогресс",
                NewGame_Click);

            resetButton.BackColor = Color.FromArgb(125, 53, 53);

            AddToPage(settingsPage, resetButton);

            // Строка состояния.

            statusLabel.Dock = DockStyle.Fill;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            statusLabel.ForeColor = Color.Khaki;
            statusLabel.Text = "Добро пожаловать! Нажми на пиццу.";

            root.Controls.Add(statusLabel, 0, 2);

            ResumeLayout(true);
        }

        private static void ConfigureButton(Button button)
        {
            button.Width = 150;
            button.Height = 44;
            button.Margin = new Padding(4);

            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor =
                Color.FromArgb(80, 107, 86);
            button.FlatAppearance.MouseDownBackColor =
                Color.FromArgb(105, 129, 83);

            button.BackColor = ButtonColor;
            button.ForeColor = Color.White;

            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.Font = new Font(
                "Segoe UI", 10, FontStyle.Bold);
        }

        private static Button MakeButton(
            string text,
            EventHandler handler)
        {
            var button = new Button();

            ConfigureButton(button);

            button.Text = text;
            button.Click += handler;

            return button;
        }

        private FlowLayoutPanel MakePage(string title)
        {
            var page = new TabPage(title)
            {
                BackColor = PanelColor,
                ForeColor = Color.White
            };

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                WrapContents = false,
                FlowDirection = FlowDirection.TopDown,
                Padding = new Padding(10),
                BackColor = PanelColor
            };

            flow.SizeChanged += (_, _) => ResizePage(flow);

            page.Controls.Add(flow);
            tabs.TabPages.Add(page);

            return flow;
        }

        private static void AddToPage(
            FlowLayoutPanel page,
            Control control)
        {
            control.Margin = new Padding(4, 6, 4, 6);

            page.Controls.Add(control);

            ResizePage(page);
        }

        private static void ResizePage(FlowLayoutPanel page)
        {
            int width = Math.Max(
                100,
                page.ClientSize.Width -
                page.Padding.Horizontal -
                SystemInformation.VerticalScrollBarWidth -
                12);

            foreach (Control control in page.Controls)
            {
                if (control.Width != width)
                    control.Width = width;
            }
        }

        private static void ConfigureInfoLabel(
            Label label,
            int height)
        {
            label.AutoSize = false;
            label.Height = height;
            label.Padding = new Padding(8);
            label.ForeColor = Color.White;
            label.TextAlign = ContentAlignment.TopLeft;
        }

        // ==========================================================
        // СОБЫТИЯ ФОРМЫ
        // ==========================================================

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            LoadGame(manual: false);

            lastUpdateUtc = DateTime.UtcNow;
            lastAutosaveUtc = DateTime.UtcNow;

            Render();

            gameTimer.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            if (e.Cancel)
                return;

            gameTimer.Stop();

            SyncTime();
            CheckAchievements();
            SaveGame(showMessage: false);
        }

        private void GameTimer_Tick(object? sender, EventArgs e)
        {
            SyncTime();

            UpdateHardBossBattle();
            CheckAchievements();

            bool achievementReceived = CheckAchievements();

            Render();

            bool autosaveDue =
                (DateTime.UtcNow - lastAutosaveUtc).TotalSeconds >= 30;

            if (autosaveDue || achievementReceived)
            {
                lastAutosaveUtc = DateTime.UtcNow;
                SaveGame(showMessage: false);
            }
        }

        // ==========================================================
        // ОБРАБОТЧИКИ КНОПОК
        // ==========================================================

        private void Pizza_Click(object? sender, EventArgs e)
        {
            RunAction(() =>
            {
                state.Clicks++;

                AddPizza(ClickIncome, produced: true);

                PlayClick();
            });
        }

        private void Save_Click(object? sender, EventArgs e)
        {
            SyncTime();
            CheckAchievements();

            SaveGame(showMessage: true);

            Render();
        }

        private void Load_Click(object? sender, EventArgs e)
        {
            if (!ConfirmPaused(
                "Загрузить сохранение?\n" +
                "Несохранённые изменения пропадут."))
            {
                return;
            }

            LoadGame(manual: true);
            Render();
        }

        private void NewGame_Click(object? sender, EventArgs e)
        {
            if (!ConfirmPaused(
                "Начать новую игру?\n\n" +
                "Все ресурсы, улучшения и достижения будут сброшены."))
            {
                return;
            }

            state = new SaveData();

            battleActive = false;
            savingAllowed = true;

            lastUpdateUtc = DateTime.UtcNow;
            lastAutosaveUtc = DateTime.UtcNow;

            SaveGame(showMessage: false);

            Notify("Новая пиццерия открыта!");

            Render();
        }

        private void Order_Click(object? sender, EventArgs e)
        {
            RunAction(StartOrder, save: true);
        }

        private void StartBoss_Click(object? sender, EventArgs e)
        {
            StartHardBossBattle();
        }

        private void Attack_Click(object? sender, EventArgs e)
        {
            HitHardBoss();
        }

        private void Rebirth_Click(object? sender, EventArgs e)
        {
            RunAction(Rebirth, save: true);
        }

        private void About_Click(object? sender, EventArgs e)
        {
            bool wasRunning = gameTimer.Enabled;

            SyncTime();
            gameTimer.Stop();

            try
            {
                MessageBox.Show(
                    this,
                    "Cowabunga Clicker!\n\n" +
                    "Учебная игра на C# Windows Forms.\n\n" +
                    "Нажимай на пиццу, улучшай героев,\n" +
                    "выполняй заказы и побеждай боссов.\n\n" +
                    "Разработчик: укажи свои ФИО и группу.\n\n" +
                    "Изображения рисуются средствами System.Drawing.\n" +
                    "WAV-звук создаётся программно.\n" +
                    "Внешние изображения и звуковые файлы не нужны.\n\n" +
                    "Документация:\n" +
                    "https://learn.microsoft.com/dotnet/desktop/winforms/",
                    "Об игре",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            finally
            {
                lastUpdateUtc = DateTime.UtcNow;

                if (wasRunning)
                    gameTimer.Start();
            }
        }

        private void RunAction(Action action, bool save = false)
        {
            SyncTime();

            action();

            bool achievementReceived = CheckAchievements();

            Render();

            if (save || achievementReceived)
                SaveGame(showMessage: false);
        }

        private void Notify(string message)
        {
            statusLabel.Text = message;
        }

        // Во время подтверждения игра приостанавливается.
        private bool ConfirmPaused(string message)
        {
            bool wasRunning = gameTimer.Enabled;

            SyncTime();
            gameTimer.Stop();

            DateTime pauseStarted = DateTime.UtcNow;

            try
            {
                return MessageBox.Show(
                    this,
                    message,
                    "Cowabunga Clicker!",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) == DialogResult.Yes;
            }
            finally
            {
                DateTime now = DateTime.UtcNow;
                TimeSpan pause = now - pauseStarted;

                if (state.OrderActive)
                    state.OrderDeadlineUtc =
                        state.OrderDeadlineUtc.Add(pause);

                if (battleActive)
                    battleDeadlineUtc = battleDeadlineUtc.Add(pause);

                if (state.BoostUntilUtc > pauseStarted)
                    state.BoostUntilUtc =
                        state.BoostUntilUtc.Add(pause);

                lastUpdateUtc = now;

                if (wasRunning)
                    gameTimer.Start();

                UpdateHardBossBattle();
                CheckAchievements();
            }
        }

        // ==========================================================
        // ВРЕМЯ И ПРОИЗВОДСТВО
        // ==========================================================

        private void SyncTime()
        {
            DateTime now = DateTime.UtcNow;

            if (now > lastUpdateUtc)
                AdvanceTime(lastUpdateUtc, now, offline: false);

            lastUpdateUtc = now;

            if (battleActive && now >= battleDeadlineUtc)
            {
                battleActive = false;

                Notify(
                    "Время боя закончилось. " +
                    "Улучши героев и попробуй снова.");
            }
        }

        private void AdvanceTime(
            DateTime from,
            DateTime to,
            bool offline)
        {
            if (to <= from)
                return;

            DateTime productiveEnd = to;

            if (offline && (to - from).TotalHours > 3)
                productiveEnd = from.AddHours(3);

            DateTime cursor = from;

            // Делим время по моментам окончания ускорителя,
            // заказа и лимита офлайн-дохода.
            while (cursor < to)
            {
                if (state.OrderActive &&
                    state.OrderDeadlineUtc <= cursor)
                {
                    state.OrderActive = false;
                    Notify("Заказ просрочен. Можно принять новый.");
                }

                DateTime end = to;

                if (productiveEnd > cursor &&
                    productiveEnd < end)
                {
                    end = productiveEnd;
                }

                if (state.BoostUntilUtc > cursor &&
                    state.BoostUntilUtc < end)
                {
                    end = state.BoostUntilUtc;
                }

                if (state.OrderActive &&
                    state.OrderDeadlineUtc > cursor &&
                    state.OrderDeadlineUtc < end)
                {
                    end = state.OrderDeadlineUtc;
                }

                if (cursor < productiveEnd)
                {
                    double boost =
                        state.BoostUntilUtc > cursor ? 2 : 1;

                    double seconds = (end - cursor).TotalSeconds;

                    AddPizza(
                        BasePassiveIncome * boost * seconds,
                        produced: true);
                }

                cursor = end;
            }

            if (state.OrderActive &&
                state.OrderDeadlineUtc <= to)
            {
                state.OrderActive = false;
                Notify("Заказ просрочен. Можно принять новый.");
            }
        }

        private void AddPizza(double amount, bool produced)
        {
            if (!double.IsFinite(amount) || amount <= 0)
                return;

            state.Pizza += amount;

            if (!produced)
                return;

            state.RunProduced += amount;
            state.LifetimeProduced += amount;

            if (!state.OrderActive)
                return;

            state.OrderProgress += amount;

            if (state.OrderProgress < state.OrderTarget)
                return;

            state.OrderActive = false;
            state.OrdersCompleted++;

            // Награда не считается произведённой пиццей.
            state.Pizza += state.OrderReward;

            Notify(
                $"Заказ выполнен! " +
                $"+{Number(state.OrderReward)} пиццы.");
        }

        // ==========================================================
        // ПОКУПКИ
        // ==========================================================

        private double Balance(string currency)
        {
            return currency switch
            {
                "mutagen" => state.Mutagen,
                "super" => state.SuperMutagen,
                _ => state.Pizza
            };
        }

        private void BuyUpgrade(Upgrade upgrade)
        {
            double price = Price(upgrade);

            if (!double.IsFinite(price))
            {
                Notify("Достигнут предел стоимости улучшения.");
                return;
            }

            if (Balance(upgrade.Currency) < price)
            {
                Notify("Недостаточно ресурсов.");
                return;
            }

            switch (upgrade.Currency)
            {
                case "mutagen":
                    state.Mutagen -= price;
                    break;

                case "super":
                    state.SuperMutagen -= price;
                    break;

                default:
                    state.Pizza -= price;
                    break;
            }

            state.Levels[upgrade.Id] = Level(upgrade.Id) + 1;

            if (upgrade.Id == "boost")
            {
                DateTime start =
                    state.BoostUntilUtc > DateTime.UtcNow
                        ? state.BoostUntilUtc
                        : DateTime.UtcNow;

                state.BoostUntilUtc = start.AddSeconds(60);
            }

            PlayClick();

            Notify($"Куплено: {upgrade.Name}.");
        }

        // ==========================================================
        // ЗАКАЗЫ
        // ==========================================================

        private void StartOrder()
        {
            if (state.OrderActive)
                return;

            state.OrderTarget = Math.Ceiling(
                500 * Math.Pow(
                    1.35,
                    Math.Min(state.OrdersCompleted, 100)));

            state.OrderReward =
                Math.Ceiling(state.OrderTarget * 0.35);

            state.OrderProgress = 0;
            state.OrderDeadlineUtc = DateTime.UtcNow.AddMinutes(5);
            state.OrderActive = true;

            Notify(
                "Заказ принят! Учитывается новая пицца " +
                "от кликов и автоматического производства.");
        }

        // ==========================================================
        // БОССЫ
        // ==========================================================

        private void StartBattle()
        {
            if (battleActive ||
                state.DefeatedBosses >= bosses.Length)
            {
                return;
            }

            Boss boss = bosses[state.DefeatedBosses];

            bossHealth = boss.Health;
            battleDeadlineUtc = DateTime.UtcNow.AddSeconds(25);
            battleActive = true;

            Notify($"Бой начался: {boss.Name}!");
        }

        private void AttackBoss()
        {
            if (!battleActive)
                return;

            bossHealth = Math.Max(0, bossHealth - AttackDamage);

            PlayClick();

            if (bossHealth > 0)
                return;

            Boss boss = bosses[state.DefeatedBosses];

            state.Mutagen += boss.Reward;
            state.DefeatedBosses++;

            battleActive = false;

            Notify(
                $"Победа над {boss.Name}! " +
                $"+{boss.Reward} мутагена.");

            SaveGame(showMessage: false);
        }

        // ==========================================================
        // ДОСТИЖЕНИЯ
        // ==========================================================

        private bool AwardAchievement(
            string id,
            bool condition,
            string title,
            double pizzaReward,
            int mutagenReward)
        {
            if (!condition || state.Achievements.Contains(id))
                return false;

            state.Achievements.Add(id);

            AddPizza(pizzaReward, produced: false);
            state.Mutagen += mutagenReward;

            Notify(
                $"Достижение «{title}»! " +
                $"+{Number(pizzaReward)} пиццы, " +
                $"+{mutagenReward} мутагена.");

            return true;
        }

        private bool CheckAchievements()
        {
            bool changed = false;

            changed |= AwardAchievement(
                "click100",
                state.Clicks >= 100,
                "Первые 100 кликов",
                100,
                1);

            changed |= AwardAchievement(
                "bot",
                Level("don") >= 1,
                "Автоматизация",
                150,
                1);

            changed |= AwardAchievement(
                "pizza1000",
                state.LifetimeProduced >= 1000,
                "Тысяча пицц",
                250,
                2);

            changed |= AwardAchievement(
                "boss",
                state.DefeatedBosses >= 1,
                "Первая победа",
                500,
                2);

            changed |= AwardAchievement(
                "orders",
                state.OrdersCompleted >= 5,
                "Служба доставки",
                1000,
                3);

            changed |= AwardAchievement(
                "rebirth",
                state.Rebirths >= 1,
                "Новое начало",
                500,
                2);

            bool allHeroesDeveloped =
                new[] { "mike", "raph", "don", "leo" }
                .All(id => Level(id) >= 10);

            changed |= AwardAchievement(
                "win",
                state.DefeatedBosses >= bosses.Length &&
                allHeroesDeveloped,
                "Cowabunga!",
                5000,
                10);

            return changed;
        }

        private string AchievementLine(
            string id,
            string title,
            string description)
        {
            string mark =
                state.Achievements.Contains(id) ? "✓" : "○";

            return $"{mark} {title}\n{description}";
        }

        // ==========================================================
        // ПЕРЕРОЖДЕНИЕ
        // ==========================================================

        private void Rebirth()
        {
            int reward = RebirthReward;

            if (reward < 1)
                return;

            if (!ConfirmPaused(
                $"Получить {reward} супермутагена?\n\n" +
                "Пицца, мутаген, обычные улучшения,\n" +
                "текущий заказ и прогресс боссов сбросятся.\n\n" +
                "Достижения, статистика и постоянные\n" +
                "улучшения сохранятся."))
            {
                return;
            }

            SaveData old = state;

            state = new SaveData
            {
                SuperMutagen = old.SuperMutagen + reward,
                LifetimeProduced = old.LifetimeProduced,
                Clicks = old.Clicks,
                OrdersCompleted = old.OrdersCompleted,
                Rebirths = old.Rebirths + 1,
                SoundEnabled = old.SoundEnabled,

                Achievements =
                    new HashSet<string>(old.Achievements),

                Levels = new Dictionary<string, int>
                {
                    ["super"] =
                        old.Levels.GetValueOrDefault("super")
                }
            };

            battleActive = false;
            lastUpdateUtc = DateTime.UtcNow;

            Notify(
                $"Перерождение завершено! " +
                $"+{reward} супермутагена.");
        }

        // ==========================================================
        // СОХРАНЕНИЕ И ЗАГРУЗКА
        // ==========================================================

        private void SaveGame(bool showMessage)
        {
            if (!savingAllowed)
            {
                if (showMessage)
                {
                    Notify(
                        "Сохранение отключено после ошибки загрузки. " +
                        "Проверь файл или начни новую игру.");
                }

                return;
            }

            try
            {
                SyncTime();

                state.SavedAtUtc = lastUpdateUtc;

                Directory.CreateDirectory(
                    Path.GetDirectoryName(savePath)!);

                string json = JsonSerializer.Serialize(
                    state,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    });

                string temporaryPath = savePath + ".tmp";

                File.WriteAllText(
                    temporaryPath,
                    json,
                    Encoding.UTF8);

                File.Move(
                    temporaryPath,
                    savePath,
                    overwrite: true);

                if (showMessage)
                    Notify("Игра сохранена.");
            }
            catch (Exception ex)
            {
                Notify("Ошибка сохранения: " + ex.Message);
            }
        }

        private static bool ValidNumber(double value)
        {
            return double.IsFinite(value) &&
                   value >= 0 &&
                   value <= 1e200;
        }

        private bool IsValidSave(SaveData data)
        {
            if (data.Version != 1 ||
                data.Levels == null ||
                data.Achievements == null)
            {
                return false;
            }

            if (data.Clicks < 0 ||
                data.Rebirths < 0 ||
                data.OrdersCompleted < 0 ||
                data.DefeatedBosses < 0 ||
                data.DefeatedBosses > bosses.Length)
            {
                return false;
            }

            double[] values =
            {
                data.Pizza,
                data.Mutagen,
                data.SuperMutagen,
                data.RunProduced,
                data.LifetimeProduced,
                data.OrderTarget,
                data.OrderProgress,
                data.OrderReward
            };

            if (values.Any(value => !ValidNumber(value)))
                return false;

            if (data.Levels.Values.Any(
                level => level < 0 || level > 10000))
            {
                return false;
            }

            if (data.OrderActive && data.OrderTarget <= 0)
                return false;

            return true;
        }

        private void LoadGame(bool manual)
        {
            if (!File.Exists(savePath))
            {
                lastUpdateUtc = DateTime.UtcNow;

                Notify(
                    manual
                        ? "Сохранение пока не создано."
                        : "Добро пожаловать! Нажми на пиццу.");

                return;
            }

            try
            {
                string json = File.ReadAllText(
                    savePath,
                    Encoding.UTF8);

                SaveData? loaded =
                    JsonSerializer.Deserialize<SaveData>(json);

                if (loaded == null || !IsValidSave(loaded))
                {
                    throw new InvalidDataException(
                        "Сохранение повреждено " +
                        "или имеет неподдерживаемый формат.");
                }

                state = loaded;

                battleActive = false;
                savingAllowed = true;

                DateTime now = DateTime.UtcNow;
                DateTime from = state.SavedAtUtc.ToUniversalTime();

                if (from > now)
                    from = now;

                double before = state.RunProduced;

                AdvanceTime(from, now, offline: true);

                double offlineIncome =
                    state.RunProduced - before;

                lastUpdateUtc = now;
                lastAutosaveUtc = now;

                CheckAchievements();

                // Сразу записываем результат, чтобы офлайн-доход
                // не выдавался повторно при следующей загрузке.
                SaveGame(showMessage: false);

                Notify(
                    "Игра загружена. Офлайн-доход: " +
                    Number(offlineIncome) + " пиццы.");
            }
            catch (Exception ex)
            {
                // Не затираем повреждённый файл автосохранением.
                savingAllowed = false;

                lastUpdateUtc = DateTime.UtcNow;

                Notify(
                    "Ошибка загрузки: " + ex.Message +
                    " Для сброса используй «Новая игра».");
            }
        }

        // ==========================================================
        // ОБНОВЛЕНИЕ ИНТЕРФЕЙСА
        // ==========================================================

        private void Render()
        {
            DateTime now = DateTime.UtcNow;

            countersLabel.Text =
                $"ПИЦЦА: {Number(state.Pizza)}\n" +
                $"Мутаген: {Number(state.Mutagen)}\n" +
                $"Супермутаген: {Number(state.SuperMutagen)}";

            double boostSeconds = Math.Max(
                0,
                (state.BoostUntilUtc - now).TotalSeconds);

            ratesLabel.Text =
                $"За клик: {Number(ClickIncome)}\n" +
                $"В секунду: {Number(PassiveIncome)}\n" +
                (boostSeconds > 0
                    ? $"Ускоритель ×2: " +
                      $"{Math.Ceiling(boostSeconds)} сек."
                    : $"Произведено: {Number(state.RunProduced)}");

            foreach (Upgrade upgrade in upgrades)
            {
                double price = Price(upgrade);

                string currencyName = upgrade.Currency switch
                {
                    "mutagen" => "мутагена",
                    "super" => "супермутагена",
                    _ => "пиццы"
                };

                Button button = upgradeButtons[upgrade.Id];

                button.Text =
                    $"{upgrade.Name} — уровень {Level(upgrade.Id)}\n" +
                    $"{upgrade.Description}\n" +
                    $"Купить: {Number(price)} {currencyName}";

                button.Enabled =
                    double.IsFinite(price) &&
                    Balance(upgrade.Currency) >= price;
            }

            // Заказ.

            if (state.OrderActive)
            {
                int seconds = (int)Math.Clamp(
                    (state.OrderDeadlineUtc - now).TotalSeconds,
                    0,
                    300);

                orderLabel.Text =
                    $"Приготовь {Number(state.OrderTarget)} пиццы.\n\n" +
                    $"Прогресс: {Number(state.OrderProgress)} / " +
                    $"{Number(state.OrderTarget)}\n" +
                    $"Осталось: {seconds / 60:00}:{seconds % 60:00}\n" +
                    $"Награда: {Number(state.OrderReward)} пиццы.";

                orderProgress.Value = (int)Math.Clamp(
                    state.OrderProgress /
                    state.OrderTarget * 100,
                    0,
                    100);
            }
            else
            {
                orderLabel.Text =
                    "Прими заказ на приготовление пиццы.\n\n" +
                    "Учитывается производство после принятия заказа.\n" +
                    "Покупки не уменьшают прогресс.\n\n" +
                    $"Выполнено заказов: {state.OrdersCompleted}.";

                orderProgress.Value = 0;
            }

            orderButton.Enabled = !state.OrderActive;

            // Боссы.

            RenderHardBossBattle();

            // Перерождение.

            rebirthLabel.Text =
                "ПЕРЕРОЖДЕНИЕ\n\n" +
                $"Произведено за прохождение: " +
                $"{Number(state.RunProduced)}\n" +
                "Минимум для перерождения: 100 000 пиццы.\n\n" +
                $"Доступная награда: {RebirthReward} супермутагена.\n\n" +
                "Сбросятся: пицца, мутаген, обычные улучшения,\n" +
                "текущий заказ и прогресс боссов.\n\n" +
                "Сохранятся: супермутаген, постоянные улучшения,\n" +
                "достижения и общая статистика.";

            rebirthButton.Enabled = RebirthReward >= 1;

            // Достижения.

            achievementsLabel.Text = string.Join(
                "\n\n",
                new[]
                {
                    AchievementLine(
                        "click100",
                        "Первые 100 кликов",
                        "100 нажатий. Награда: 100 пиццы и 1 мутаген."),

                    AchievementLine(
                        "bot",
                        "Автоматизация",
                        "Купить Донателло. Награда: 150 пиццы и 1 мутаген."),

                    AchievementLine(
                        "pizza1000",
                        "Тысяча пицц",
                        "Произвести 1 000 пиццы. Награда: 250 пиццы и 2 мутагена."),

                    AchievementLine(
                        "boss",
                        "Первая победа",
                        "Победить босса. Награда: 500 пиццы и 2 мутагена."),

                    AchievementLine(
                        "orders",
                        "Служба доставки",
                        "Выполнить 5 заказов. Награда: 1 000 пиццы и 3 мутагена."),

                    AchievementLine(
                        "rebirth",
                        "Новое начало",
                        "Переродиться. Награда: 500 пиццы и 2 мутагена."),

                    AchievementLine(
                        "win",
                        "Cowabunga!",
                        "Победить всех боссов и развить героев до уровня 10.\n" +
                        "Награда: 5 000 пиццы и 10 мутагена.")
                });

            if (soundCheckBox.Checked != state.SoundEnabled)
                soundCheckBox.Checked = state.SoundEnabled;
        }

        // ==========================================================
        // ИЗОБРАЖЕНИЯ
        // ==========================================================

        private static Bitmap CreatePizzaImage(int size)
        {
            var bitmap = new Bitmap(size, size);

            using Graphics graphics = Graphics.FromImage(bitmap);

            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            graphics.ScaleTransform(
                size / 256f,
                size / 256f);

            using var crust =
                new SolidBrush(Color.FromArgb(183, 109, 44));

            using var cheese =
                new SolidBrush(Color.FromArgb(255, 207, 77));

            using var tomato =
                new SolidBrush(Color.FromArgb(202, 62, 50));

            using var outline =
                new Pen(Color.FromArgb(83, 55, 33), 6);

            using var herbs =
                new Pen(Color.FromArgb(63, 128, 57), 6);

            graphics.FillEllipse(crust, 10, 10, 236, 236);
            graphics.FillEllipse(cheese, 26, 26, 204, 204);
            graphics.DrawEllipse(outline, 10, 10, 236, 236);

            Point[] toppings =
            {
                new(79, 74),
                new(162, 72),
                new(124, 125),
                new(72, 167),
                new(168, 168)
            };

            foreach (Point point in toppings)
            {
                graphics.FillEllipse(
                    tomato,
                    point.X - 18,
                    point.Y - 18,
                    36,
                    36);
            }

            graphics.DrawLine(herbs, 111, 49, 122, 59);
            graphics.DrawLine(herbs, 192, 114, 204, 123);
            graphics.DrawLine(herbs, 100, 197, 112, 187);
            graphics.DrawLine(herbs, 49, 115, 59, 126);

            return bitmap;
        }

        private static Bitmap CreateUpgradeIcon(
            string id,
            Color color)
        {
            var bitmap = new Bitmap(64, 64);

            using Graphics graphics = Graphics.FromImage(bitmap);

            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            using var accent = new SolidBrush(color);
            using var green =
                new SolidBrush(Color.FromArgb(91, 166, 83));
            using var dark =
                new SolidBrush(Color.FromArgb(28, 37, 31));
            using var white = new SolidBrush(Color.White);
            using var outline =
                new Pen(Color.FromArgb(21, 29, 22), 2);

            bool isHero =
                id == "mike" ||
                id == "raph" ||
                id == "don" ||
                id == "leo";

            if (isHero)
            {
                graphics.FillEllipse(green, 5, 6, 54, 53);
                graphics.DrawEllipse(outline, 5, 6, 54, 53);

                graphics.FillRectangle(accent, 5, 22, 54, 15);

                graphics.FillEllipse(white, 13, 26, 15, 7);
                graphics.FillEllipse(white, 36, 26, 15, 7);

                graphics.FillEllipse(dark, 22, 26, 4, 7);
                graphics.FillEllipse(dark, 38, 26, 4, 7);

                graphics.DrawArc(outline, 22, 40, 22, 8, 0, 180);
            }
            else if (id == "oven")
            {
                graphics.FillRectangle(accent, 6, 8, 52, 48);
                graphics.DrawRectangle(outline, 6, 8, 52, 48);

                graphics.FillRectangle(dark, 13, 25, 38, 24);

                using var flame = new SolidBrush(AccentColor);

                graphics.FillPolygon(
                    flame,
                    new[]
                    {
                        new Point(18, 45),
                        new Point(25, 29),
                        new Point(32, 38),
                        new Point(39, 27),
                        new Point(47, 45)
                    });

                graphics.FillEllipse(white, 14, 14, 6, 6);
                graphics.FillEllipse(white, 27, 14, 6, 6);
                graphics.FillEllipse(white, 40, 14, 6, 6);
            }
            else
            {
                graphics.FillRectangle(accent, 26, 5, 13, 26);
                graphics.FillEllipse(accent, 13, 24, 39, 35);

                graphics.DrawEllipse(outline, 13, 24, 39, 35);
                graphics.DrawRectangle(outline, 26, 5, 13, 19);

                graphics.FillEllipse(white, 23, 34, 7, 7);
                graphics.FillEllipse(white, 36, 44, 5, 5);
            }

            return bitmap;
        }

        // ==========================================================
        // WAV-ЗВУК
        // ==========================================================

        private void CreateClickSound()
        {
            try
            {
                const int sampleRate = 22050;
                const int sampleCount = 1102;
                const int dataSize = sampleCount * 2;

                soundStream = new MemoryStream();

                using (var writer = new BinaryWriter(
                    soundStream,
                    Encoding.ASCII,
                    leaveOpen: true))
                {
                    writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                    writer.Write(36 + dataSize);

                    writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                    writer.Write(Encoding.ASCII.GetBytes("fmt "));

                    writer.Write(16);
                    writer.Write((short)1);
                    writer.Write((short)1);

                    writer.Write(sampleRate);
                    writer.Write(sampleRate * 2);

                    writer.Write((short)2);
                    writer.Write((short)16);

                    writer.Write(Encoding.ASCII.GetBytes("data"));
                    writer.Write(dataSize);

                    for (int i = 0; i < sampleCount; i++)
                    {
                        double fade =
                            1 - (double)i / sampleCount;

                        double wave = Math.Sin(
                            2 * Math.PI * 660 * i / sampleRate);

                        short sample =
                            (short)(wave * fade * 5000);

                        writer.Write(sample);
                    }
                }

                soundStream.Position = 0;

                soundPlayer = new SoundPlayer(soundStream);
                soundPlayer.Load();
            }
            catch
            {
                soundPlayer?.Dispose();
                soundPlayer = null;

                soundStream?.Dispose();
                soundStream = null;
            }
        }

        private void PlayClick()
        {
            if (!state.SoundEnabled || soundPlayer == null)
                return;

            DateTime now = DateTime.UtcNow;

            if ((now - lastSoundUtc).TotalMilliseconds < 70)
                return;

            lastSoundUtc = now;

            try
            {
                soundPlayer.Play();
            }
            catch
            {
                // Ошибка звукового устройства не останавливает игру.
            }
        }

        // ==========================================================
        // ОСВОБОЖДЕНИЕ РЕСУРСОВ
        // ==========================================================

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                gameTimer.Dispose();

                soundPlayer?.Dispose();
                soundStream?.Dispose();

                foreach (Image image in images)
                    image.Dispose();
            }

            base.Dispose(disposing);
        }

        // Фактическое максимальное здоровье текущего противника.
        private double hardBossMaxHealth;

        // Здоровье, которое босс может восстановить за один бой.
        private double hardBossHealBudget;

        // Время начала боя.
        private DateTime hardBattleStartedUtc;

        // Время последнего обновления механик.
        private DateTime hardLastUpdateUtc;

        // Ограничение частоты ударов.
        private DateTime hardLastHitUtc = DateTime.MinValue;

        // Бой длится дольше, но противники используют защиту.
        private const int HardBattleSeconds = 45;

        // Максимум 8 ударов в секунду.
        // Это уменьшает преимущество автокликеров.
        private const int MinimumHitIntervalMs = 125;

        private int HardBossIndex => Math.Clamp(
            state.DefeatedBosses,
            0,
            bosses.Length - 1);

        private double HardBattleElapsed =>
            Math.Max(
                0,
                (DateTime.UtcNow - hardBattleStartedUtc).TotalSeconds);

        // Броня появляется у третьего босса и выше.
        // Последние боссы блокируют до 40% обычного урона.
        private double HardBossArmor =>
            Math.Clamp((HardBossIndex - 1) * 0.03, 0, 0.40);

        // Каждые восемь секунд на две секунды открывается слабое место.
        private bool HardBossWeakPoint =>
            battleActive &&
            HardBattleElapsed % 8 >= 6;

        // Последние восемь противников впадают в ярость
        // после потери 65% здоровья.
        private bool HardBossEnraged =>
            battleActive &&
            HardBossIndex >= 8 &&
            bossHealth <= hardBossMaxHealth * 0.35;

        // Механический щит: первые две секунды каждого
        // десятисекундного цикла босс получает меньше урона.
        private bool HardBossShield =>
            battleActive &&
            HardBossIndex >= 4 &&
            HardBattleElapsed % 10 < 2;

        private void StartHardBossBattle()
        {
            SyncTime();

            if (battleActive ||
                state.DefeatedBosses >= bosses.Length)
            {
                return;
            }

            Boss boss = bosses[state.DefeatedBosses];

            // После перерождения враги становятся сильнее,
            // но рост ограничен, чтобы прохождение оставалось возможным.
            double rebirthScale =
                1 + 0.10 * Math.Min(state.Rebirths, 10);

            hardBossMaxHealth = Math.Ceiling(
                boss.Health * rebirthScale);

            bossHealth = hardBossMaxHealth;

            DateTime now = DateTime.UtcNow;

            hardBattleStartedUtc = now;
            hardLastUpdateUtc = now;
            hardLastHitUtc = DateTime.MinValue;

            battleDeadlineUtc =
                now.AddSeconds(HardBattleSeconds);

            // Регенерация есть у каждого третьего босса,
            // начиная с шестого.
            bool canRegenerate =
                HardBossIndex >= 5 &&
                (HardBossIndex + 1) % 3 == 0;

            // За бой можно восстановить максимум 12% здоровья.
            hardBossHealBudget = canRegenerate
                ? hardBossMaxHealth * 0.12
                : 0;

            battleActive = true;

            Notify(
                $"Бой: {boss.Name}. " +
                "Следи за щитом и открытием слабого места!");

            Render();
        }

        private void HitHardBoss()
        {
            SyncTime();
            UpdateHardBossBattle();

            if (!battleActive)
            {
                Render();
                return;
            }

            DateTime now = DateTime.UtcNow;

            if ((now - hardLastHitUtc).TotalMilliseconds <
                MinimumHitIntervalMs)
            {
                return;
            }

            hardLastHitUtc = now;

            double damage = AttackDamage;

            if (HardBossWeakPoint)
            {
                // Попадание в слабое место игнорирует броню.
                damage *= 3;
            }
            else
            {
                damage *= 1 - HardBossArmor;

                if (HardBossShield)
                    damage *= 0.30;

                // В ярости противник дополнительно
                // уменьшает обычный входящий урон.
                if (HardBossEnraged)
                    damage *= 0.80;
            }

            // Даже слабый удар должен наносить урон.
            damage = Math.Max(1, damage);

            bossHealth = Math.Max(0, bossHealth - damage);

            PlayClick();

            if (bossHealth > 0)
            {
                Render();
                return;
            }

            Boss defeated = bosses[state.DefeatedBosses];

            battleActive = false;
            state.DefeatedBosses++;

            // При повторных прохождениях награда тоже растёт.
            double rewardScale =
                1 + 0.10 * Math.Min(state.Rebirths, 10);

            double reward = Math.Ceiling(
                defeated.Reward * rewardScale);

            state.Mutagen += reward;

            CheckAchievements();

            Notify(
                $"Победа над «{defeated.Name}»! " +
                $"+{Number(reward)} мутагена.");

            SaveGame(showMessage: false);
            Render();
        }

        private void UpdateHardBossBattle()
        {
            if (!battleActive)
                return;

            DateTime now = DateTime.UtcNow;

            // Не начисляем регенерацию за пределами времени боя.
            DateTime until = now < battleDeadlineUtc
                ? now
                : battleDeadlineUtc;

            double seconds = Math.Max(
                0,
                (until - hardLastUpdateUtc).TotalSeconds);

            hardLastUpdateUtc = until;

            if (seconds > 0 &&
                hardBossHealBudget > 0 &&
                bossHealth > 0 &&
                bossHealth < hardBossMaxHealth)
            {
                // Восстановление 0,4% максимального здоровья в секунду.
                double heal = Math.Min(
                    hardBossMaxHealth * 0.004 * seconds,
                    hardBossHealBudget);

                heal = Math.Min(
                    heal,
                    hardBossMaxHealth - bossHealth);

                bossHealth += heal;
                hardBossHealBudget -= heal;
            }

            if (now >= battleDeadlineUtc)
            {
                battleActive = false;

                Notify(
                    "Время боя закончилось. " +
                    "Улучши Рафаэля и Леонардо и попробуй снова.");
            }
        }

        private void RenderHardBossBattle()
        {
            bool completed =
                state.DefeatedBosses >= bosses.Length;

            if (completed)
            {
                bossLabel.Text =
                    $"Все {bosses.Length} боссов побеждены!\n\n" +
                    "Технодром остановлен.\n" +
                    "После перерождения начнётся новое прохождение.";

                bossProgress.Value = 0;

                startBossButton.Enabled = false;
                attackButton.Enabled = false;

                return;
            }

            Boss boss = bosses[state.DefeatedBosses];

            double rebirthScale =
                1 + 0.10 * Math.Min(state.Rebirths, 10);

            double maxHealth = battleActive
                ? hardBossMaxHealth
                : Math.Ceiling(boss.Health * rebirthScale);

            double currentHealth = battleActive
                ? bossHealth
                : maxHealth;

            int seconds = battleActive
                ? (int)Math.Ceiling(Math.Max(
                    0,
                    (battleDeadlineUtc - DateTime.UtcNow).TotalSeconds))
                : HardBattleSeconds;

            string phase;

            if (!battleActive)
                phase = "Ожидание начала боя";
            else if (HardBossWeakPoint)
                phase = "СЛАБОЕ МЕСТО! Урон ×3";
            else if (HardBossShield)
                phase = "ЩИТ! Дождись его отключения";
            else if (HardBossEnraged)
                phase = "ЯРОСТЬ! Защита усилена";
            else
                phase = "Обычная фаза";

            double reward = Math.Ceiling(
                boss.Reward * rebirthScale);

            bossLabel.Text =
                $"Босс {state.DefeatedBosses + 1} / {bosses.Length}: " +
                $"{boss.Name}\n" +
                $"Здоровье: {Number(currentHealth)} / " +
                $"{Number(maxHealth)}\n" +
                $"Броня: {HardBossArmor:P0} | " +
                $"Твой урон: {Number(AttackDamage)}\n" +
                $"Награда: {Number(reward)} мутагена\n" +
                $"Время: {seconds} сек.\n" +
                phase;

            bossProgress.Value = (int)Math.Clamp(
                currentHealth / maxHealth * 100,
                0,
                100);

            startBossButton.Text =
                $"Начать бой — {HardBattleSeconds} секунд";

            startBossButton.Enabled = !battleActive;
            attackButton.Enabled = battleActive;

            attackButton.Text = HardBossWeakPoint
                ? "УДАР В СЛАБОЕ МЕСТО! ×3"
                : "АТАКОВАТЬ";
        }
    }
}