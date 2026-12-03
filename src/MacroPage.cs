using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class MacroPage : GamePage
    {
        private readonly AppPreferences _prefs;
        private readonly ChoiceRow _trigger;
        private readonly ChoiceRow _action;
        private readonly LabeledToggle _enabled;
        private readonly LabeledSlider _delay;
        private readonly LabeledSlider _repeat;
        private readonly LabeledSlider _random;
        private readonly TextBox _key;
        private readonly ActionButton _add;
        private readonly ActionButton _test;
        private readonly ActionButton _clear;
        private readonly UiText _hint;
        private readonly UiText _status;

        private readonly TextBox _name;
        private readonly ActionButton _macroNew;
        private readonly ActionButton _macroCopy;
        private readonly ActionButton _macroDelete;
        private readonly string[] _triggers;
        private int _chipHover = -1;

        private string _currentKey = "E";
        private bool _busy;

        private MacroConfig M
        {
            get { return _prefs.Macro; }
        }

        // Появление нового шага: выезд на 12 px за 160 мс.
        private readonly PacedTimer _stepAnim;
        private int _stepStart;
        private int _stepIndex = -1;

        public event EventHandler ConfigChanged;
        public event EventHandler TestRequested;

        public MacroPage(AppPreferences prefs)
            : base("Макрос", "Простая последовательность на мышь и клавиатуру")
        {
            _prefs = prefs;
            MacroConfig macro = _prefs.Macro;

            _stepAnim = new PacedTimer();
            _stepAnim.Interval = Anim.FrameMs;
            _stepAnim.Tick += delegate
            {
                Invalidate();
                if (Anim.Progress(_stepStart, 160) >= 1f)
                {
                    _stepIndex = -1;
                    _stepAnim.Stop();
                }
            };

            _triggers = new string[] { "F6", "F7", "F9", "Mouse4", "Mouse5", "Ctrl+Alt+M" };
            int triggerIndex = TriggerIndex(macro.Trigger);
            _trigger = new ChoiceRow("Триггер", _triggers, triggerIndex);
            _trigger.SetBounds(34, 106, 604, 34);
            _trigger.ValueChanged += delegate
            {
                M.Trigger = _triggers[_trigger.SelectedIndex];
                RaiseConfig();
            };
            Controls.Add(_trigger);

            _enabled = new LabeledToggle("Макрос включён", macro.Enabled);
            _enabled.SetBounds(34, 148, 604, 28);
            _enabled.ValueChanged += delegate
            {
                M.Enabled = _enabled.On;
                RaiseConfig();
            };
            Controls.Add(_enabled);

            _action = new ChoiceRow("Действие", new string[] { "ЛКМ", "ПКМ", "СКМ", "Колесо ↑", "Колесо ↓", "Клавиша" }, 0);
            _action.SetBounds(34, 184, 604, 34);
            _action.ValueChanged += delegate
            {
                if (_action.SelectedIndex == 5)
                {
                    _key.Focus();
                    _hint.Set("Нажмите нужную клавишу — можно с Ctrl, Alt или Shift.", Theme.Tiny, Theme.Muted);
                }
                else
                {
                    _hint.Set("Клик будет отправлен в активное окно игры.", Theme.Tiny, Theme.Muted);
                }
                Invalidate();
            };
            Controls.Add(_action);

            _key = new TextBox();
            StyleBox(_key);
            _key.SetBounds(34, 248, 220, 30);
            _key.ReadOnly = true;
            _key.TabStop = true;
            _key.Cursor = Cursors.IBeam;
            _key.Text = _currentKey;
            _key.KeyDown += OnKeyCapture;
            _key.Enter += delegate { _key.BackColor = Theme.SurfaceHover; };
            _key.Leave += delegate { _key.BackColor = Theme.SurfaceRaised; };
            Controls.Add(_key);

            _hint = new UiText("Нажмите на поле и введите клавишу.");
            _hint.TextColor = Theme.Muted;
            _hint.TextFont = Theme.Tiny;
            _hint.Wrap = false;
            _hint.SetBounds(266, 252, 372, 24);
            Controls.Add(_hint);

            _delay = new LabeledSlider("Задержка", " мс", 20, 600, 50);
            _delay.Step = 10;
            _delay.SetBounds(34, 288, 604, 34);
            Controls.Add(_delay);

            _repeat = new LabeledSlider("Повторы", " ×", 1, 20, macro.Repeat);
            _repeat.Step = 1;
            _repeat.SetBounds(34, 476, 604, 34);
            _repeat.ValueChanged += delegate
            {
                M.Repeat = Math.Max(1, _repeat.Value);
                RaiseConfig();
            };
            Controls.Add(_repeat);

            _random = new LabeledSlider("Случайная", " мс", 0, 500, macro.RandomDelayMs);
            _random.Step = 10;
            _random.SetBounds(34, 516, 604, 34);
            _random.ValueChanged += delegate
            {
                M.RandomDelayMs = Math.Max(0, _random.Value);
                RaiseConfig();
            };
            Controls.Add(_random);

            _add = new ActionButton("+ Добавить шаг", ActionKind.Primary);
            _add.SetBounds(34, 332, 196, 38);
            _add.Click += delegate { AddStep(); };
            Controls.Add(_add);

            _test = new ActionButton("Проверить", ActionKind.Soft);
            _test.SetBounds(240, 332, 160, 38);
            _test.Click += delegate
            {
                EventHandler h = TestRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_test);

            _clear = new ActionButton("Очистить", ActionKind.Ghost);
            _clear.SetBounds(410, 332, 228, 38);
            _clear.Click += delegate { ClearSteps(); };
            Controls.Add(_clear);

            _status = new UiText("Готов к работе. Выберите действие и добавьте шаг.");
            _status.TextColor = Theme.Muted;
            _status.TextFont = Theme.Small;
            _status.Plate = true;
            _status.PlateColor = Theme.ControlBg;
            _status.SetBounds(34, 396, 604, 42);
            Controls.Add(_status);

            _name = new TextBox();
            _name.SetBounds(34, 52, 604, 34);
            StyleBox(_name);
            _name.Font = Theme.BodyBold;
            _name.MaxLength = 24;
            _name.Text = macro.Name;
            _name.TextChanged += delegate
            {
                M.Name = _name.Text.Trim().Length == 0 ? "Макрос " + (_prefs.MacroIndex + 1) : _name.Text.Trim();
                Invalidate();
                RaiseConfig();
            };
            Controls.Add(_name);

            _macroNew = new ActionButton("+ МАКРОС", ActionKind.Primary);
            _macroNew.SetBounds(346, 554, 92, 32);
            _macroNew.Click += delegate { AddMacro(); };
            Controls.Add(_macroNew);

            _macroCopy = new ActionButton("КОПИЯ", ActionKind.Soft);
            _macroCopy.SetBounds(444, 554, 92, 32);
            _macroCopy.Click += delegate { CopyMacro(); };
            Controls.Add(_macroCopy);

            _macroDelete = new ActionButton("УДАЛИТЬ", ActionKind.Ghost);
            _macroDelete.SetBounds(542, 554, 96, 32);
            _macroDelete.Click += delegate { DeleteMacro(); };
            Controls.Add(_macroDelete);

            RefreshCounters();
            RefreshMacroBar();
        }

        private void RaiseConfig()
        {
            EventHandler h = ConfigChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void SetStatus(string text, bool accent)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)delegate { SetStatus(text, accent); });
                return;
            }
            _status.Text = text;
            _status.TextColor = accent ? Theme.Accent : Theme.Muted;
            _status.Invalidate();
        }

        public void SetRunning(bool running)
        {
            _busy = running;
            _test.Caption = running ? "Выполняется..." : "Проверить";
            _test.EnabledLook = !running;
            _test.Invalidate();
        }

        private void RefreshCounters()
        {
            int count = _prefs.Macro.Steps.Count;
            _add.EnabledLook = count < 8;
            _add.Caption = count >= 8 ? "Максимум 8 шагов" : "+ Добавить шаг";
            _add.Invalidate();
            _clear.EnabledLook = count > 1;
            _clear.Invalidate();
            Invalidate();
        }

        private int TriggerIndex(string trigger)
        {
            for (int i = 0; i < _triggers.Length; i++)
            {
                if (string.Equals(_triggers[i], trigger, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return 0;
        }

        private string FreeTrigger()
        {
            for (int t = 0; t < _triggers.Length; t++)
            {
                bool used = false;
                for (int i = 0; i < _prefs.Macros.Count; i++)
                {
                    if (string.Equals(_prefs.Macros[i].Trigger, _triggers[t], StringComparison.OrdinalIgnoreCase))
                    {
                        used = true;
                        break;
                    }
                }
                if (!used) return _triggers[t];
            }
            return _triggers[_prefs.Macros.Count % _triggers.Length];
        }

        private void RefreshMacroBar()
        {
            int count = _prefs.Macros.Count;
            _macroNew.EnabledLook = count < AppPreferences.MaxMacros;
            _macroNew.Caption = count >= AppPreferences.MaxMacros ? "Максимум " + AppPreferences.MaxMacros : "+ МАКРОС";
            _macroNew.Invalidate();
            _macroCopy.EnabledLook = count < AppPreferences.MaxMacros;
            _macroCopy.Invalidate();
            _macroDelete.EnabledLook = count > 1;
            _macroDelete.Invalidate();
            Invalidate();
        }

        private void SelectMacro(int index)
        {
            _prefs.EnsureMacros();
            if (index < 0 || index >= _prefs.Macros.Count || index == _prefs.MacroIndex) return;
            _prefs.MacroIndex = index;
            ReloadFromActive();
            RaiseConfig();
        }

        public void ReloadFromActive()
        {
            _prefs.EnsureMacros();
            MacroConfig m = _prefs.Macro;
            _name.Text = m.Name;
            _trigger.SetIndexSilent(TriggerIndex(m.Trigger));
            _enabled.On = m.Enabled;
            _repeat.Value = Math.Max(1, m.Repeat);
            _random.Value = Math.Max(0, m.RandomDelayMs);
            RefreshCounters();
            RefreshMacroBar();
        }

        private void AddMacro()
        {
            _prefs.EnsureMacros();
            if (_prefs.Macros.Count >= AppPreferences.MaxMacros)
            {
                SetStatus("Больше " + AppPreferences.MaxMacros + " макросов не нужно — удалите лишний.", false);
                return;
            }
            MacroConfig m = new MacroConfig();
            m.EnsureId();
            m.Name = "Макрос " + (_prefs.Macros.Count + 1);
            m.Trigger = FreeTrigger();
            m.Enabled = false;
            _prefs.Macros.Add(m);
            _prefs.MacroIndex = _prefs.Macros.Count - 1;
            RaiseConfig();
            ReloadFromActive();
            SetStatus("Добавлен " + m.Name + " · триггер " + m.Trigger + ". Включите его переключателем.", true);
        }

        private void CopyMacro()
        {
            _prefs.EnsureMacros();
            if (_prefs.Macros.Count >= AppPreferences.MaxMacros)
            {
                SetStatus("Больше " + AppPreferences.MaxMacros + " макросов не нужно — удалите лишний.", false);
                return;
            }
            MacroConfig source = _prefs.Macro;
            MacroConfig copy = source.Copy();
            copy.Id = "";
            copy.EnsureId();
            copy.Name = (source.Name + " копия").Trim();
            if (copy.Name.Length > 24) copy.Name = copy.Name.Substring(0, 24);
            copy.Trigger = FreeTrigger();
            copy.Enabled = false;
            _prefs.Macros.Add(copy);
            _prefs.MacroIndex = _prefs.Macros.Count - 1;
            RaiseConfig();
            ReloadFromActive();
            SetStatus("Копия готова: " + copy.Name + " · " + copy.Steps.Count + " шагов, триггер " + copy.Trigger + ".", true);
        }

        private void DeleteMacro()
        {
            _prefs.EnsureMacros();
            if (_prefs.Macros.Count <= 1)
            {
                SetStatus("Последний макрос удалить нельзя — его можно просто выключить.", false);
                return;
            }
            string name = _prefs.Macro.Name;
            _prefs.Macros.RemoveAt(_prefs.MacroIndex);
            if (_prefs.MacroIndex >= _prefs.Macros.Count) _prefs.MacroIndex = _prefs.Macros.Count - 1;
            RaiseConfig();
            ReloadFromActive();
            SetStatus("Удалён " + name + ".", false);
        }

        private const float ChipY = 596f;

        private RectangleF ChipRect(int index)
        {
            int count = Math.Max(1, _prefs.Macros.Count);
            const float gap = 8f;
            float w = (604f - gap * (count - 1)) / count;
            return new RectangleF(34f + index * (w + gap), ChipY, w, 46f);
        }

        private void AddStep()
        {
            MacroConfig macro = _prefs.Macro;
            if (macro.Steps.Count >= 8)
            {
                SetStatus("В последовательности уже 8 шагов — удалите лишний.", false);
                return;
            }
            MacroAction action = MacroAction.LeftClick;
            switch (_action.SelectedIndex)
            {
                case 1: action = MacroAction.RightClick; break;
                case 2: action = MacroAction.MiddleClick; break;
                case 3: action = MacroAction.WheelUp; break;
                case 4: action = MacroAction.WheelDown; break;
                case 5: action = MacroAction.Key; break;
            }
            MacroStep step = new MacroStep(action, _currentKey, _delay.Value);
            step.Sanitize();
            macro.Steps.Add(step);
            _stepIndex = macro.Steps.Count - 1;
            _stepStart = Environment.TickCount;
            if (Anim.Smooth) _stepAnim.Start();
            SetStatus("Шаг добавлен: " + step.ActionLabel() + " · " + step.DelayMs + " мс", true);
            RefreshCounters();
            RaiseConfig();
        }

        private void ClearSteps()
        {
            _prefs.Macro.Steps.Clear();
            _prefs.Macro.Steps.Add(new MacroStep(MacroAction.LeftClick, "E", 50));
            SetStatus("Последовательность сброшена к одному клику ЛКМ.", false);
            RefreshCounters();
            RaiseConfig();
        }

        private void OnKeyCapture(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu) return;
            string g = MacroEngine.EncodeGesture(e.KeyCode, e.Control, e.Shift, e.Alt);
            if (string.IsNullOrEmpty(g)) return;
            _currentKey = g;
            _key.Text = g;
            _action.SelectedIndex = 5;
            _hint.Set("Записано: " + MacroEngine.KeyLabel(g), Theme.Tiny, Theme.Accent);
            Invalidate();
        }

        private RectangleF StepRect(int index)
        {
            return new RectangleF(688f, 96f + index * 56f, 324f, 48f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = -1;
            for (int i = 0; i < _prefs.Macros.Count; i++)
            {
                if (ChipRect(i).Contains(e.X, e.Y))
                {
                    hover = i;
                    break;
                }
            }
            if (hover != _chipHover)
            {
                _chipHover = hover;
                Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_chipHover != -1)
            {
                _chipHover = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            for (int i = 0; i < _prefs.Macros.Count; i++)
            {
                if (ChipRect(i).Contains(e.X, e.Y))
                {
                    SelectMacro(i);
                    return;
                }
            }
            for (int i = 0; i < _prefs.Macro.Steps.Count && i < 8; i++)
            {
                RectangleF r = StepRect(i);
                if (r.Contains(e.X, e.Y) && e.X > r.Right - 40f && _prefs.Macro.Steps.Count > 1)
                {
                    _prefs.Macro.Steps.RemoveAt(i);
                    SetStatus("Шаг " + (i + 1) + " удалён.", false);
                    RefreshCounters();
                    RaiseConfig();
                    return;
                }
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0f, 0f, Width, Height), Theme.Bg, Theme.BgDeep, 35f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF left = new RectangleF(16f, 8f, 640f, 650f);
            RectangleF right = new RectangleF(672f, 8f, 356f, 650f);
            DrawCard(g, left, "МАКРОС", "", Theme.Accent);
            DrawCard(g, right, "ПОСЛЕДОВАТЕЛЬНОСТЬ", "До 8 шагов", Theme.Accent);

            Theme.DrawText(g, "ШАГ 1  ·  НАСТРОЙТЕ", Theme.Tiny, Theme.MutedDim, 34f, 88f);
            Theme.DrawText(g, "КЛАВИША", Theme.Tiny, Theme.MutedDim, 34f, 230f);
            Theme.DrawText(g, "ПОВТОРЫ И РАЗБРОС", Theme.Tiny, Theme.MutedDim, 34f, 456f);
            
            DrawMacroBar(g);
            

            Theme.DrawText(g, "НАЖМИТЕ × СПРАВА ОТ ШАГА, ЧТОБЫ УДАЛИТЬ", Theme.Tiny, Theme.MutedDim, 688f, 70f);
            DrawSteps(g);

            Theme.DrawText(g, "СТАТУС", Theme.Tiny, Theme.MutedDim, 34f, 376f);
        }

        private void DrawMacroBar(Graphics g)
        {
            Theme.DrawText(g, "МАКРОСЫ · ДО " + AppPreferences.MaxMacros, Theme.Tiny, Theme.MutedDim, 34f, 562f);
            for (int i = 0; i < _prefs.Macros.Count; i++)
            {
                MacroConfig m = _prefs.Macros[i];
                RectangleF r = ChipRect(i);
                bool active = i == _prefs.MacroIndex;
                bool hover = i == _chipHover;
                using (GraphicsPath path = Theme.RoundRect(r, Theme.ControlRadius))
                {
                    using (SolidBrush fill = new SolidBrush(active ? Theme.Alpha(Theme.Accent, 40) : (hover ? Theme.SurfaceHover : Theme.ControlBg)))
                    {
                        g.FillPath(fill, path);
                    }
                    using (Pen edge = new Pen(active ? Theme.Accent : Theme.GlassBorder, active ? 1.6f : 1f))
                    {
                        g.DrawPath(edge, path);
                    }
                }
                Theme.DrawTextCentered(g, Theme.Fit("М" + (i + 1) + " · " + m.Name, Theme.SmallBold, r.Width - 14f), Theme.SmallBold, active ? Theme.Text : Theme.Muted, new RectangleF(r.X, r.Y + 6f, r.Width, 16f));
                string sub = m.Trigger + " · " + m.Steps.Count + " · " + (m.Enabled ? "вкл" : "выкл");
                Theme.DrawTextCentered(g, Theme.Fit(sub, Theme.Tiny, r.Width - 12f), Theme.Tiny, m.Enabled ? Theme.Accent : Theme.MutedDim, new RectangleF(r.X, r.Y + 24f, r.Width, 14f));
            }
        }

        private void DrawSteps(Graphics g)
        {
            List<MacroStep> steps = _prefs.Macro.Steps;
            if (steps.Count == 0)
            {
                Theme.DrawText(g, "Пока нет шагов. Добавьте первый.", Theme.Body, Theme.Muted, 688f, 110f);
                return;
            }
            for (int i = 0; i < steps.Count && i < 8; i++)
            {
                MacroStep step = steps[i];
                RectangleF r = StepRect(i);

                int alpha = 255;
                if (i == _stepIndex)
                {
                    float t = Anim.Progress(_stepStart, 160);
                    float eased = Anim.EaseOutCubic(t);
                    r.Y += 12f * (1f - eased);
                    alpha = (int)(255f * eased);
                    if (alpha < 24) alpha = 24;
                }

                using (GraphicsPath p = Theme.RoundRect(r, Theme.ControlRadius))
                using (LinearGradientBrush b = Theme.CardBrush(r))
                {
                    g.FillPath(b, p);
                }
                if (alpha < 255)
                {
                    using (GraphicsPath p = Theme.RoundRect(r, Theme.ControlRadius))
                    using (SolidBrush veil = new SolidBrush(Color.FromArgb(255 - alpha, Theme.Bg)))
                    {
                        g.FillPath(veil, p);
                    }
                }
                using (GraphicsPath p = Theme.RoundRect(r, Theme.ControlRadius))
                using (Pen edge = new Pen(Theme.GlassBorder, 1f))
                {
                    g.DrawPath(edge, p);
                }
                using (SolidBrush num = new SolidBrush(Theme.AccentDark)) g.FillEllipse(num, r.X + 10f, r.Y + 12f, 24f, 24f);
                Theme.DrawTextCentered(g, (i + 1).ToString(), Theme.Tiny, Theme.AccentBright, new RectangleF(r.X + 10f, r.Y + 12f, 24f, 24f));
                Theme.DrawText(g, step.ActionLabel(), Theme.BodyBold, Theme.Text, r.X + 45f, r.Y + 8f);
                Theme.DrawText(g, step.DelayMs + " мс задержка", Theme.Tiny, Theme.Muted, r.X + 45f, r.Y + 27f);
                using (Pen p = new Pen(Theme.Alpha(Theme.Danger, 100), 1f))
                {
                    g.DrawLine(p, r.Right - 24f, r.Y + 17f, r.Right - 14f, r.Y + 27f);
                    g.DrawLine(p, r.Right - 14f, r.Y + 17f, r.Right - 24f, r.Y + 27f);
                }
            }
            if (steps.Count < 8)
            {
                float y = 96f + steps.Count * 56f;
                Theme.DrawText(g, "Свободно ещё: " + (8 - steps.Count) + " из 8", Theme.Tiny, Theme.MutedDim, 688f, y + 8f);
            }
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            _key.BackColor = Theme.SurfaceRaised;
            _key.ForeColor = Theme.Text;
            Invalidate(true);
        }
    }
}
