using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DayClock
{
    internal sealed class DesktopJournal
    {
        private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
        private static readonly DateTime EarliestDay = new DateTime(1900, 1, 1);

        private readonly Window window;
        private readonly JournalStore store;
        private readonly DatePicker journalDate;
        private readonly DatePicker firstDate;
        private readonly TextBox activityName;
        private readonly TextBox subeventName;
        private readonly TextBox firstTime;
        private readonly TextBox notes;
        private readonly DispatcherTimer timer;
        private readonly List<TimelineItem> liveItems = new List<TimelineItem>();
        private JournalState state;
        private DateTime today;
        private DateTime selectedDay;
        private bool settingDate;
        private bool settingNote;
        private bool notesDirty;
        private bool backdating;
        private bool insertingSubevent;
        private bool exiting;
        private WindowState restoredState = WindowState.Normal;

        public DesktopJournal(Window window, JournalStore store, JournalState state)
        {
            this.window = window;
            this.store = store;
            this.state = state;
            today = DateTime.Today;
            selectedDay = today;

            journalDate = Control<DatePicker>("JournalDate");
            firstDate = Control<DatePicker>("FirstDate");
            activityName = Control<TextBox>("ActivityName");
            subeventName = Control<TextBox>("SubeventName");
            firstTime = Control<TextBox>("FirstTime");
            notes = Control<TextBox>("NotesBox");
            journalDate.DisplayDateStart = EarliestDay;
            firstDate.DisplayDateStart = EarliestDay;
            firstDate.DisplayDateEnd = today;

            ActionButton.Click += delegate { ChangeActivity(); };
            activityName.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                ChangeActivity();
            };
            activityName.TextChanged += delegate { SetActivityError(null); };
            firstDate.SelectedDateChanged += delegate { SetActivityError(null); };
            firstTime.TextChanged += delegate { SetActivityError(null); };
            Control<Button>("BackdateButton").Click += delegate { ToggleBackdating(); };
            Control<Button>("InsertSubeventButton").Click += delegate { ToggleSubeventForm(); };
            Control<Button>("StartSubeventButton").Click += delegate { ChangeSubevent(false); };
            Control<Button>("StopSubeventButton").Click += delegate { ChangeSubevent(true); };
            subeventName.TextChanged += delegate { SetActivityError(null); };
            subeventName.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                ChangeSubevent(false);
            };

            Control<Button>("PreviousDayButton").Click += delegate { SelectDay(selectedDay.AddDays(-1)); };
            Control<Button>("NextDayButton").Click += delegate { SelectDay(selectedDay.AddDays(1)); };
            Control<Button>("TodayButton").Click += delegate { SelectDay(today); };
            journalDate.SelectedDateChanged += delegate
            {
                if (!settingDate) SelectDay(journalDate.SelectedDate ?? selectedDay);
            };
            notes.TextChanged += delegate
            {
                if (settingNote) return;
                notesDirty = true;
                SaveNote();
            };
            AttachOptionsMenu();
            window.Closing += OnClosing;
            window.StateChanged += delegate
            {
                if (window.WindowState != WindowState.Minimized) restoredState = window.WindowState;
            };

            RenderActivity();
            RenderDay();
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            timer.Tick += delegate { UpdateClock(); };
            window.Closed += delegate { timer.Stop(); };
            UpdateClock();
            timer.Start();
        }

        private Button ActionButton { get { return Control<Button>("ActionButton"); } }

        private T Control<T>(string name) where T : class
        {
            return (T)window.FindName(name);
        }

        private void AttachOptionsMenu()
        {
            var button = Control<Button>("OptionsButton");
            var export = new MenuItem { Header = "导出存档…" };
            export.Click += delegate { ExportJournal(); };
            var import = new MenuItem { Header = "导入存档…" };
            import.Click += delegate { ImportJournal(); };
            var quit = new MenuItem { Header = "退出日刻" };
            quit.Click += delegate { Quit(); };
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            menu.Items.Add(export);
            menu.Items.Add(import);
            menu.Items.Add(new Separator());
            menu.Items.Add(quit);
            button.ContextMenu = menu;
            button.Click += delegate
            {
                import.IsEnabled = IsEmptyJournal();
                menu.IsOpen = true;
            };
            menu.Opened += delegate { import.IsEnabled = IsEmptyJournal(); };
        }

        private bool IsEmptyJournal()
        {
            return state.active == null && state.entries.Count == 0 && state.notes.Count == 0 && !notesDirty;
        }

        private void ExportJournal()
        {
            var picker = new SaveFileDialog
            {
                Title = "导出日刻存档",
                Filter = "日刻存档 (*.json)|*.json",
                DefaultExt = ".json",
                FileName = "日刻存档-" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            };
            if (picker.ShowDialog(window) != true) return;

            try
            {
                var snapshot = notesDirty ? Journal.SetNote(state, selectedDay, notes.Text) : state;
                store.Export(picker.FileName, snapshot);
            }
            catch (Exception error)
            {
                MessageBox.Show(window, "无法导出存档。\n\n" + error.Message, "导出存档", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ImportJournal()
        {
            if (!IsEmptyJournal()) return;

            var picker = new OpenFileDialog { Title = "导入日刻记录", Filter = "日刻记录 (*.json)|*.json" };
            if (picker.ShowDialog(window) != true) return;

            JournalState imported;
            try
            {
                imported = JournalStore.ReadFile(picker.FileName);
            }
            catch (Exception error)
            {
                MessageBox.Show(window, "无法读取这份记录。\n\n" + error.Message, "导入记录", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!Save(imported)) return;
            backdating = false;
            RenderActivity();
            RenderDay();
            UpdateClock();
        }

        private void ToggleBackdating()
        {
            backdating = !backdating;
            if (backdating && !firstDate.SelectedDate.HasValue)
            {
                firstDate.SelectedDate = today;
                firstTime.Text = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            SetActivityError(null);
            RenderActivity();
            if (backdating) firstDate.Focus();
        }

        private long? BackdatedStart()
        {
            if (!backdating) return null;
            TimeSpan time;
            if (!firstDate.SelectedDate.HasValue ||
                !TimeSpan.TryParseExact(firstTime.Text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out time))
            {
                throw new ArgumentException("请选择日期，并输入 24 小时制时间，例如 23:30。");
            }
            return Journal.FromLocal(firstDate.SelectedDate.Value.Date + time);
        }

        private void ChangeActivity()
        {
            var ending = state.active != null;
            if (!ApplyActivityChange(now => ending ? Journal.Stop(state, now) : Journal.Start(state, activityName.Text, now, BackdatedStart()))) return;

            activityName.Clear();
            subeventName.Clear();
            backdating = false;
            insertingSubevent = false;
            RenderChangeToday();
            if (ending) activityName.Focus();
            else ActionButton.Focus();
        }

        private void ToggleSubeventForm()
        {
            insertingSubevent = !insertingSubevent;
            SetActivityError(null);
            RenderActivity();
            if (insertingSubevent) subeventName.Focus();
            else subeventName.Clear();
        }

        private void ChangeSubevent(bool ending)
        {
            if (!ApplyActivityChange(now => ending ? Journal.StopSubevent(state, now) : Journal.StartSubevent(state, subeventName.Text, now))) return;

            subeventName.Clear();
            insertingSubevent = false;
            RenderChangeToday();
            Control<Button>(ending ? "InsertSubeventButton" : "StopSubeventButton").Focus();
        }

        private bool ApplyActivityChange(Func<long, JournalState> transition)
        {
            SetActivityError(null);
            if (!SaveNote()) return false;

            try
            {
                return Save(transition(Journal.Now()));
            }
            catch (ArgumentException error)
            {
                SetActivityError(error.Message);
                return false;
            }
            catch (InvalidOperationException error)
            {
                SetActivityError(error.Message);
                return false;
            }
        }

        private void RenderChangeToday()
        {
            today = DateTime.Today;
            selectedDay = today;
            firstDate.DisplayDateEnd = today;
            RenderActivity();
            RenderDay();
            UpdateClock();
        }

        private void RenderActivity()
        {
            var active = state.active;
            var canBackdate = active == null && !state.pendingStart.HasValue;
            Show("NamePanel", active == null);
            Show("BackdateButton", canBackdate);
            Show("BackdatePanel", canBackdate && backdating);
            Control<Button>("BackdateButton").Content = backdating ? "取消补记" : "补记开始时间";
            var subevent = Journal.ActiveSubevent(state);
            ActionButton.Content = active == null ? "开始事项" : subevent == null ? "结束事项" : "结束事项和小事件";
            Control<TextBlock>("CurrentHeading").Text = active == null ? "" : active.title;
            Show("CurrentHeading", active != null);
            Show("ActiveElapsed", active != null);

            Show("SubeventArea", active != null);
            Show("InsertSubeventButton", subevent == null);
            Control<Button>("InsertSubeventButton").Content = insertingSubevent ? "取消插入" : "插入小事件";
            Show("SubeventForm", active != null && subevent == null && insertingSubevent);
            Show("ActiveSubeventPanel", subevent != null);
            SetText("ActiveSubeventTitle", subevent == null ? "" : subevent.title);

            var pendingStart = state.pendingStart;
            Show("BoundaryLabel", pendingStart.HasValue);
            if (pendingStart.HasValue)
            {
                var start = Journal.ToLocal(pendingStart.Value);
                var format = start.Date == today ? "HH:mm:ss" : "M月d日 HH:mm:ss";
                Control<TextBlock>("BoundaryLabel").Text = "从 " + start.ToString(format, Chinese) + " 开始";
            }
        }

        private void RenderDay()
        {
            UpdateDatePicker();
            settingNote = true;
            notes.Text = Journal.Note(state, selectedDay);
            settingNote = false;
            RenderTimeline();
        }

        private void UpdateDatePicker()
        {
            settingDate = true;
            journalDate.DisplayDateEnd = today;
            journalDate.SelectedDate = selectedDay;
            settingDate = false;
            Control<Button>("PreviousDayButton").IsEnabled = selectedDay > EarliestDay;
            Control<Button>("NextDayButton").IsEnabled = selectedDay < today;
            Control<Button>("TodayButton").IsEnabled = selectedDay != today;
        }

        private void SelectDay(DateTime date)
        {
            date = date.Date;
            if (date < EarliestDay || date > today || !SaveNote())
            {
                UpdateDatePicker();
                return;
            }
            if (date == selectedDay) return;
            selectedDay = date;
            RenderDay();
        }

        private void RenderTimeline()
        {
            liveItems.Clear();
            var items = new List<TimelineItem>();
            foreach (var row in Journal.Timeline(state, selectedDay, Journal.Now()))
            {
                AddTimelineItem(items, row, false);
                foreach (var subevent in row.Subevents)
                {
                    AddTimelineItem(items, subevent, true);
                }
            }
            Control<ListBox>("TimelineList").ItemsSource = items;
            Show("TimelineList", items.Count > 0);
            Show("TimelineEmpty", items.Count == 0);
        }

        private void AddTimelineItem(List<TimelineItem> items, JournalRow row, bool isSubevent)
        {
            var start = row.ContinuesFromPreviousDay ? "00:00" : Journal.ToLocal(row.Start).ToString("HH:mm:ss");
            var end = row.Active ? "进行中" : row.ContinuesIntoNextDay ? "24:00" : Journal.ToLocal(row.End).ToString("HH:mm:ss");
            var item = new TimelineItem(row, start + " – " + end, FormatDuration(row.Duration), isSubevent);
            items.Add(item);
            if (item.IsActive) liveItems.Add(item);
        }

        private void UpdateClock()
        {
            var now = Journal.Now();
            var clock = Journal.ToLocal(now);
            if (today != clock.Date)
            {
                var followingToday = selectedDay == today;
                today = clock.Date;
                firstDate.DisplayDateEnd = today;
                if (followingToday && SaveNote())
                {
                    selectedDay = today;
                    RenderDay();
                }
                else
                {
                    UpdateDatePicker();
                    RenderTimeline();
                }
                RenderActivity();
            }

            SetText("ClockTime", clock.ToString("HH:mm"));
            SetText("ClockSeconds", clock.ToString(":ss"));
            SetText("ClockDate", clock.ToString("yyyy年M月d日 dddd", Chinese));
            var clockLabel = Control<TextBlock>("ClockTime");
            var accessibleTime = "当前时间 " + clock.ToString("HH:mm:ss");
            if (AutomationProperties.GetName(clockLabel) != accessibleTime) AutomationProperties.SetName(clockLabel, accessibleTime);
            Control<RotateTransform>("ClockHand").Angle = clock.TimeOfDay.TotalHours * 15;
            if (state.active != null) SetText("ActiveElapsed", FormatElapsed(now - state.active.start));
            var subevent = Journal.ActiveSubevent(state);
            if (subevent != null) SetText("ActiveSubeventElapsed", FormatElapsed(now - subevent.start));
            foreach (var item in liveItems) item.Duration = FormatDuration(now - item.Start);
        }

        private bool SaveNote()
        {
            if (!notesDirty) return true;
            if (!Save(Journal.SetNote(state, selectedDay, notes.Text))) return false;
            notesDirty = false;
            return true;
        }

        private bool Save(JournalState revised)
        {
            try
            {
                store.Save(revised);
                state = revised;
                Show("StorageError", false);
                return true;
            }
            catch (Exception error)
            {
                SetText("StorageError", "无法保存到本机。" + error.Message);
                Show("StorageError", true);
                return false;
            }
        }

        private void OnClosing(object sender, CancelEventArgs args)
        {
            if (exiting) return;
            args.Cancel = true;
            SaveNote();
            window.Dispatcher.BeginInvoke(new Action(HideToTray));
        }

        private void HideToTray()
        {
            if (exiting) return;
            window.Hide();
            window.ShowInTaskbar = false;
        }

        public void Quit()
        {
            if (!SaveNote())
            {
                ShowWindow();
                if (MessageBox.Show(window, "退出后，未保存的记事将丢失。仍要退出吗？", "退出日刻",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            }
            exiting = true;
            window.Close();
        }

        public void EndSession()
        {
            SaveNote();
            exiting = true;
        }

        public void ShowWindow()
        {
            if (exiting) return;
            window.ShowInTaskbar = true;
            if (!window.IsVisible || window.WindowState == WindowState.Minimized) window.WindowState = restoredState;
            if (!window.IsVisible) window.Show();
            window.Activate();
        }

        private void Show(string name, bool visible)
        {
            Control<FrameworkElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetText(string name, string text)
        {
            var element = Control<TextBlock>(name);
            if (element.Text != text) element.Text = text;
        }

        private void SetActivityError(string message)
        {
            SetText("ActivityError", message ?? "");
            Show("ActivityError", !string.IsNullOrEmpty(message));
        }

        private static string FormatElapsed(long milliseconds)
        {
            var seconds = Math.Max(0, milliseconds / 1000);
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60);
        }

        private static string FormatDuration(long milliseconds)
        {
            var seconds = Math.Max(0, milliseconds / 1000);
            var minutes = seconds / 60;
            if (minutes >= 60) return minutes / 60 + " 小时 " + minutes % 60 + " 分钟";
            if (minutes > 0) return minutes + " 分钟";
            return seconds + " 秒";
        }
    }

    public sealed class TimelineItem : INotifyPropertyChanged
    {
        private string duration;

        internal TimelineItem(JournalRow row, string time, string duration, bool isSubevent)
        {
            Title = row.Title;
            Start = row.Start;
            Time = time;
            this.duration = duration;
            IsActive = row.Active;
            IsSubevent = isSubevent;
        }

        internal long Start { get; private set; }
        public string Title { get; private set; }
        public string Time { get; private set; }
        public bool IsActive { get; private set; }
        public bool IsSubevent { get; private set; }
        public string Duration
        {
            get { return duration; }
            set
            {
                if (duration == value) return;
                duration = value;
                var changed = PropertyChanged;
                if (changed != null) changed(this, new PropertyChangedEventArgs("Duration"));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
