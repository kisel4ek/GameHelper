using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class OptimizationPage : GamePage
    {
        private readonly ActionButton _perf;
        private readonly ActionButton _temp;
        private readonly ActionButton _dns;
        private readonly ActionButton _d3d;
        private readonly ActionButton _bin;
        private readonly ActionButton _thumbs;
        private readonly ActionButton _transparency;
        private readonly ActionButton _maxPerf;
        private readonly ActionButton _startup;
        private readonly ActionButton _power;
        private readonly ActionButton _storage;
        private readonly ActionButton _updates;
        private readonly ActionButton _boost;
        private readonly ActionButton _dvr;
        private readonly ActionButton _mm;
        private readonly ActionButton _throttle;
        private readonly ActionButton _ram;
        private readonly ActionButton _revert;
        private readonly AppPreferences _prefs;
        private readonly UiText _status;
        private readonly ActionButton[] _all;
        private bool _busy;

        public OptimizationPage(AppPreferences prefs)
            : base("Оптимизация ПК", "Безопасные действия и глубокие твики")
        {
            _prefs = prefs;
            _perf = MakeButton("Высокая производительность", 34, 164, delegate
            {
                RunAction("Включаю план высокой производительности...", false, OptimizationTools.HighPerformance);
            });
            _temp = MakeButton("Очистить Temp", 34, 204, delegate
            {
                RunAction("Очищаю временные файлы...", true,
                    "Будут удалены только временные файлы в папке Temp. Продолжить?",
                    OptimizationTools.CleanTemp);
            });
            _dns = MakeButton("Очистить DNS", 34, 244, delegate
            {
                RunAction("Очищаю кэш DNS...", false, OptimizationTools.FlushDns);
            });
            _d3d = MakeButton("Очистить кэш DX", 34, 284, delegate
            {
                RunAction("Очищаю кэш шейдеров DirectX...", true,
                    "Кэш шейдеров будет создан заново при следующем запуске игры. Продолжить?",
                    OptimizationTools.CleanD3DCache);
            });

            _bin = MakeButton("Очистить корзину", 376, 164, delegate
            {
                RunAction("Очищаю корзину...", true,
                    "Содержимое корзины будет удалено безвозвратно. Продолжить?",
                    OptimizationTools.EmptyRecycleBin);
            });
            _thumbs = MakeButton("Кэш эскизов", 376, 204, delegate
            {
                RunAction("Очищаю кэш эскизов...", true,
                    "Кэш миниатюр проводника будет создан заново. Продолжить?",
                    OptimizationTools.CleanThumbnails);
            });
            _transparency = MakeButton("Отключить прозрачность", 376, 244, delegate
            {
                RunAction("Отключаю эффекты прозрачности Windows...", false, OptimizationTools.DisableTransparency);
            });
            _maxPerf = MakeButton("Максимальная производительность", 376, 284, delegate
            {
                RunAction("Включаю максимальную схему питания...", false, OptimizationTools.MaxPerformance);
            });

            _startup = MakeButton("Автозагрузка", 718, 164, delegate
            {
                OptimizationTools.OpenStartup();
                SetStatus("Открыта вкладка автозагрузки Task Manager. Отключите лишнее вручную.", true);
            });
            _power = MakeButton("Питание Windows", 718, 204, delegate
            {
                OptimizationTools.OpenPower();
                SetStatus("Открыты настройки питания Windows.", true);
            });
            _storage = MakeButton("Хранилище", 718, 244, delegate
            {
                OptimizationTools.OpenStorage();
                SetStatus("Открыты настройки хранилища Windows.", true);
            });
            _updates = MakeButton("Драйверы и обновления", 718, 284, delegate
            {
                OptimizationTools.OpenWindowsUpdate();
                SetStatus("Открыт центр обновления Windows. Проверьте драйверы видеокарты.", true);
            });

            _boost = new ActionButton("БУСТ ИГРЫ", ActionKind.Primary);
            _boost.SetBounds(846, 350, 164, 30);
            _boost.Click += delegate
            {
                RunAction("Поднимаю приоритет выбранной игры...", false, delegate
                {
                    string exe = _prefs == null ? "" : _prefs.GraphicsGamePath;
                    return OptimizationTools.BoostProcess(exe);
                });
            };
            Controls.Add(_boost);

            _dvr = MakeDeep("Game Bar и запись", 34, 412, delegate
            {
                RunAction("Отключаю запись игр и Game Bar...", false, OptimizationTools.DisableGameDvr);
            });
            _mm = MakeDeep("Мультимедиа", 232, 412, delegate
            {
                RunAction("Настраиваю мультимедиа-профиль Windows...", false, OptimizationTools.TuneMultimedia);
            });
            _throttle = MakeDeep("Турбо CPU", 430, 412, delegate
            {
                RunAction("Отключаю энергосберегающий троттлинг...", false, OptimizationTools.DisablePowerThrottling);
            });
            _ram = MakeDeep("Освободить RAM", 628, 412, delegate
            {
                RunAction("Сжимаю рабочие наборы процессов...", false, OptimizationTools.TrimMemory);
            });
            _revert = MakeDeep("Откатить", 826, 412, delegate
            {
                RunAction("Возвращаю прежние значения реестра...", true,
                    "Все ранее изменённые GameHelper параметры реестра вернутся к прежним значениям. Продолжить?",
                    OptimizationTools.RevertTweaks);
            });

            _all = new ActionButton[] { _perf, _temp, _dns, _d3d, _bin, _thumbs, _transparency, _maxPerf, _startup, _power, _storage, _updates, _boost,
                _dvr, _mm, _throttle, _ram, _revert };

            _status = new UiText("Готово. Все действия выполняются локально и без установки сторонних программ.");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.Plate = true;
            _status.PlateColor = Theme.ControlBg;
            _status.SetBounds(34, 596, 960, 42);
            Controls.Add(_status);
        }

        private ActionButton MakeButton(string caption, int x, int y, EventHandler click)
        {
            ActionButton b = new ActionButton(caption, ActionKind.Soft);
            b.SetBounds(x, y, 290, 34);
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        private ActionButton MakeDeep(string caption, int x, int y, EventHandler click)
        {
            ActionButton b = new ActionButton(caption, ActionKind.Soft);
            b.SetBounds(x, y, 186, 34);
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        private void RunAction(string busyText, bool confirm, Func<string> action)
        {
            RunAction(busyText, confirm, "Действие удалит только временные/кэш-файлы. Продолжить?", action);
        }

        private void RunAction(string busyText, bool confirm, string confirmText, Func<string> action)
        {
            if (_busy) return;
            if (confirm)
            {
                DialogResult r = MessageBox.Show(
                    this,
                    confirmText,
                    "GameHelper",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
            }
            _busy = true;
            SetButtons(false);
            SetStatus(busyText, true);
            Thread t = new Thread(delegate()
            {
                string result = "";
                try { result = action(); }
                catch (Exception ex) { result = "Ошибка: " + ex.Message; }
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _busy = false;
                        SetButtons(true);
                        SetStatus(result, result.IndexOf("Ошибка", StringComparison.OrdinalIgnoreCase) < 0);
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Name = "GameHelper optimization";
            t.Start();
        }

        private void SetButtons(bool enabled)
        {
            for (int i = 0; i < _all.Length; i++)
            {
                _all[i].EnabledLook = enabled;
                _all[i].Invalidate();
            }
        }

        private void SetStatus(string text, bool accent)
        {
            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)delegate { SetStatus(text, accent); });
                return;
            }
            _status.Text = text;
            _status.TextColor = accent ? Theme.Accent : Theme.Warning;
            _status.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0f, 0f, Width, Height), Theme.Bg, Theme.BgDeep, 35f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF top = new RectangleF(16f, 8f, 1012f, 76f);
            using (GraphicsPath p = Theme.RoundRect(top, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
            Theme.DrawText(g, "ОПТИМИЗАЦИЯ БЕЗ РИСКА", Theme.Section, Theme.Accent, 34f, 24f);
            Theme.DrawText(g, "Только системные функции Windows. Никаких «чистильщиков» и скрытых установок.", Theme.Body, Theme.TextSoft, 34f, 44f);
            Theme.DrawTextRight(g, OptimizationTools.SystemSummary(), Theme.Tiny, Theme.Muted, new RectangleF(360f, 20f, 646f, 40f));

            RectangleF cardA = new RectangleF(16f, 100f, 326f, 232f);
            RectangleF cardB = new RectangleF(358f, 100f, 326f, 232f);
            RectangleF cardC = new RectangleF(700f, 100f, 328f, 232f);
            DrawCard(g, cardA, "БЫСТРЫЕ ДЕЙСТВИЯ", "Питание и очистка", Theme.Accent);
            DrawCard(g, cardB, "ЕЩЁ ФУНКЦИИ", "Очистка и планы", Theme.Accent);
            DrawCard(g, cardC, "ССЫЛКИ И ПРОВЕРКИ", "Windows", Theme.Accent);

            RectangleF deep = new RectangleF(16f, 338f, 1012f, 320f);
            DrawCard(g, deep, "ГЛУБЖЕ · БЕЗ РИСКА", "Запись, планировщик, питание и память", Theme.Accent);
            DrawDeepCaption(g, 34f, "DVR и Game Bar");
            DrawDeepCaption(g, 232f, "планировщик и сеть");
            DrawDeepCaption(g, 430f, "без троттлинга CPU");
            DrawDeepCaption(g, 628f, "сжать рабочие наборы");
            DrawDeepCaption(g, 826f, "прежние значения");

            Theme.DrawText(g, "Перед изменением реестра GameHelper сохраняет прежние значения в", Theme.Small, Theme.TextSoft, 34f, 486f);
            Theme.DrawText(g, @"%APPDATA%\GameHelper\tweaks-backup.ini — кнопка «Откатить» вернёт всё обратно.", Theme.Small, Theme.TextSoft, 34f, 504f);
            Theme.DrawText(g, OptimizationTools.IsAdmin()
                ? "Права администратора есть: доступны все четыре твика и полный откат."
                : "Без прав администратора работают только Game Bar и память — остальное попросит перезапуск от админа.",
                Theme.Small, OptimizationTools.IsAdmin() ? Theme.Accent : Theme.Warning, 34f, 526f);
            Theme.DrawText(g, "Твики меняют поведение Windows, а не файлы игры: обновления и античит их не замечают.", Theme.Small, Theme.Muted, 34f, 552f);

            Theme.DrawText(g, "СТАТУС", Theme.Tiny, Theme.MutedDim, 34f, 584f);
        }

        private static void DrawDeepCaption(Graphics g, float x, string text)
        {
            Theme.DrawText(g, text, Theme.Tiny, Theme.MutedDim, x, 452f);
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            _status.PlateColor = Theme.ControlBg;
            Invalidate(true);
        }
    }
}
