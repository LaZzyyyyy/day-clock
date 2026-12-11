using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DayClock
{
    public sealed class JournalEntry
    {
        public JournalEntry()
        {
            start = long.MinValue;
            subevents = new List<JournalSubevent>();
        }

        public int id { get; set; }
        public string title { get; set; }
        public long start { get; set; }
        public long? end { get; set; }
        public List<JournalSubevent> subevents { get; set; }
    }

    public sealed class JournalSubevent
    {
        public JournalSubevent()
        {
            start = long.MinValue;
        }

        public string title { get; set; }
        public long start { get; set; }
        public long? end { get; set; }
    }

    public sealed class JournalState
    {
        public List<JournalEntry> entries { get; set; }
        public JournalEntry active { get; set; }
        public long? pendingStart { get; set; }
        public Dictionary<string, string> notes { get; set; }
    }

    internal sealed class JournalRow
    {
        public JournalRow()
        {
            Subevents = new List<JournalRow>();
        }

        public string Title { get; set; }
        public long Start { get; set; }
        public long End { get; set; }
        public bool Active { get; set; }
        public long Duration { get { return End - Start; } }
        public bool ContinuesFromPreviousDay { get; set; }
        public bool ContinuesIntoNextDay { get; set; }
        public List<JournalRow> Subevents { get; private set; }
    }

    internal static class Journal
    {
        private static readonly long Earliest = DateTimeOffset.MinValue.ToUnixTimeMilliseconds();
        private static readonly long Latest = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

        public static JournalState Create()
        {
            return new JournalState
            {
                entries = new List<JournalEntry>(),
                notes = new Dictionary<string, string>(),
            };
        }

        public static long Now()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        public static DateTime ToLocal(long timestamp)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(timestamp).LocalDateTime;
        }

        public static long FromLocal(DateTime date)
        {
            DateTime local = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
            TimeZoneInfo zone = TimeZoneInfo.Local;
            if (zone.IsInvalidTime(local))
            {
                throw new ArgumentException("这个本地时间不存在，请选择另一个时间。");
            }

            TimeSpan offset = zone.GetUtcOffset(local);
            if (zone.IsAmbiguousTime(local))
            {
                TimeSpan[] offsets = zone.GetAmbiguousTimeOffsets(local);
                offset = offsets[0] > offsets[1] ? offsets[0] : offsets[1];
            }
            return new DateTimeOffset(local, offset).ToUnixTimeMilliseconds();
        }

        public static JournalState Start(JournalState state, string title, long now, long? firstStart = null)
        {
            if (state.active != null)
            {
                throw new InvalidOperationException("请先结束正在记录的事项。");
            }
            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentException("请输入事项名称。");
            }

            long start = state.pendingStart ?? firstStart ?? now;
            if (!IsTimestamp(start) || (state.pendingStart == null && start > now))
            {
                throw new ArgumentException("请输入有效的开始时间，且不能晚于当前时间。");
            }

            return new JournalState
            {
                entries = state.entries,
                active = new JournalEntry { id = state.entries.Count + 1, title = title.Trim(), start = start },
                notes = state.notes,
            };
        }

        public static JournalState Stop(JournalState state, long now)
        {
            if (state.active == null)
            {
                throw new InvalidOperationException("当前没有正在记录的事项。");
            }

            long end = Math.Max(LatestPoint(state.active), now);
            JournalSubevent activeSubevent = ActiveSubevent(state);
            List<JournalSubevent> subevents = activeSubevent == null
                ? state.active.subevents
                : EndSubevent(state.active, activeSubevent, end);
            var entries = new List<JournalEntry>(state.entries)
            {
                CopyEntry(state.active, subevents, end),
            };
            return new JournalState { entries = entries, notes = state.notes, pendingStart = end };
        }

        public static JournalSubevent ActiveSubevent(JournalState state)
        {
            if (state.active == null) return null;
            JournalSubevent last = LastSubevent(state.active);
            return last != null && !last.end.HasValue ? last : null;
        }

        public static JournalState StartSubevent(JournalState state, string title, long now)
        {
            if (state.active == null)
            {
                throw new InvalidOperationException("请先开始一件事项。");
            }
            if (ActiveSubevent(state) != null)
            {
                throw new InvalidOperationException("请先结束正在记录的小事件。");
            }
            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentException("请输入小事件名称。");
            }

            var subevents = new List<JournalSubevent>(state.active.subevents)
            {
                new JournalSubevent { title = title.Trim(), start = Math.Max(LatestPoint(state.active), now) },
            };
            return UpdateSubevents(state, subevents);
        }

        public static JournalState StopSubevent(JournalState state, long now)
        {
            JournalSubevent subevent = ActiveSubevent(state);
            if (subevent == null)
            {
                throw new InvalidOperationException("当前没有正在记录的小事件。");
            }

            return UpdateSubevents(state, EndSubevent(state.active, subevent, Math.Max(subevent.start, now)));
        }

        public static List<JournalRow> Timeline(JournalState state, DateTime localDate, long now)
        {
            long dayStart = StartOfDay(localDate.Date);
            long dayEnd = StartOfDay(localDate.Date.AddDays(1));
            var rows = new List<JournalRow>();
            foreach (JournalEntry entry in state.entries)
            {
                JournalRow row = ClipEntry(entry, dayStart, dayEnd, now);
                if (row != null) rows.Add(row);
            }
            if (state.active != null)
            {
                JournalRow row = ClipEntry(state.active, dayStart, dayEnd, now);
                if (row != null) rows.Add(row);
            }
            return rows;
        }

        public static string Note(JournalState state, DateTime localDate)
        {
            string note;
            return state.notes.TryGetValue(DateKey(localDate), out note) ? note : string.Empty;
        }

        public static JournalState SetNote(JournalState state, DateTime localDate, string text)
        {
            var notes = new Dictionary<string, string>(state.notes);
            string date = DateKey(localDate);
            if (string.IsNullOrEmpty(text)) notes.Remove(date);
            else notes[date] = text;

            return new JournalState
            {
                entries = state.entries,
                active = state.active,
                pendingStart = state.pendingStart,
                notes = notes,
            };
        }

        public static bool IsTimestamp(long timestamp)
        {
            return timestamp >= Earliest && timestamp <= Latest;
        }

        private static long StartOfDay(DateTime date)
        {
            DateTime local = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
            while (TimeZoneInfo.Local.IsInvalidTime(local))
            {
                local = local.AddMinutes(1);
            }
            return FromLocal(local);
        }

        private static string DateKey(DateTime date)
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static JournalSubevent LastSubevent(JournalEntry entry)
        {
            int count = entry.subevents.Count;
            return count == 0 ? null : entry.subevents[count - 1];
        }

        private static long LatestPoint(JournalEntry entry)
        {
            JournalSubevent last = LastSubevent(entry);
            return last == null ? entry.start : last.end ?? last.start;
        }

        private static List<JournalSubevent> EndSubevent(JournalEntry entry, JournalSubevent subevent, long end)
        {
            var subevents = new List<JournalSubevent>(entry.subevents);
            subevents[subevents.Count - 1] = new JournalSubevent { title = subevent.title, start = subevent.start, end = end };
            return subevents;
        }

        private static JournalState UpdateSubevents(JournalState state, List<JournalSubevent> subevents)
        {
            return new JournalState
            {
                entries = state.entries,
                active = CopyEntry(state.active, subevents, null),
                notes = state.notes,
            };
        }

        private static JournalEntry CopyEntry(JournalEntry entry, List<JournalSubevent> subevents, long? end)
        {
            return new JournalEntry { id = entry.id, title = entry.title, start = entry.start, end = end, subevents = subevents };
        }

        private static JournalRow ClipEntry(JournalEntry entry, long dayStart, long dayEnd, long now)
        {
            long effectiveNow = Math.Max(LatestPoint(entry), now);
            JournalSubevent last = LastSubevent(entry);
            // An instantaneous child at midnight still needs its parent row on that date.
            bool showClosingBoundary = last != null && last.start == dayStart;
            JournalRow row = Clip(entry.title, entry.start, entry.end, dayStart, dayEnd, effectiveNow, showClosingBoundary);
            if (row == null) return null;

            foreach (JournalSubevent child in entry.subevents)
            {
                JournalRow clipped = Clip(child.title, child.start, child.end, dayStart, dayEnd, effectiveNow);
                if (clipped != null) row.Subevents.Add(clipped);
            }
            return row;
        }

        private static JournalRow Clip(string title, long start, long? end, long dayStart, long dayEnd, long now, bool showClosingBoundary = false)
        {
            bool ongoing = !end.HasValue;
            long actualEnd = end ?? Math.Max(start, now);
            if (start >= dayEnd || actualEnd < dayStart) return null;
            if (!ongoing && actualEnd == dayStart && start < dayStart && !showClosingBoundary) return null;

            return new JournalRow
            {
                Title = title,
                Start = Math.Max(start, dayStart),
                End = Math.Min(actualEnd, dayEnd),
                Active = ongoing && actualEnd < dayEnd,
                ContinuesFromPreviousDay = start < dayStart,
                ContinuesIntoNextDay = actualEnd >= dayEnd,
            };
        }
    }

    internal sealed class JournalStore
    {
        private const string InvalidState = "无法读取日刻记录。请选择有效的日刻 JSON 文件。";
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string path;
        private readonly string backupPath;

        public JournalStore(string path)
        {
            this.path = Path.GetFullPath(path);
            backupPath = Path.Combine(Path.GetDirectoryName(this.path),
                Path.GetFileNameWithoutExtension(this.path) + ".backup" + Path.GetExtension(this.path));
        }

        public static string DefaultPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DayClock", "journal.json"); }
        }

        public JournalState Load()
        {
            try { return ReadPrimary(); }
            catch (FileNotFoundException error)
            {
                if (File.Exists(backupPath)) throw PrimaryError("找不到当前记录。", error);
                return Journal.Create();
            }
            catch (DirectoryNotFoundException) { return Journal.Create(); }
        }

        public static JournalState ReadFile(string path)
        {
            string json;
            try { json = File.ReadAllText(path, Utf8); }
            catch (DecoderFallbackException error) { throw new InvalidDataException(InvalidState, error); }
            return Deserialize(json);
        }

        public static JournalState Deserialize(string json)
        {
            JournalState state;
            try
            {
                state = Serializer().Deserialize<JournalState>(json);
            }
            catch (ArgumentException error) { throw new InvalidDataException(InvalidState, error); }
            catch (InvalidOperationException error) { throw new InvalidDataException(InvalidState, error); }
            catch (FormatException error) { throw new InvalidDataException(InvalidState, error); }
            catch (OverflowException error) { throw new InvalidDataException(InvalidState, error); }

            if (!IsValid(state)) throw new InvalidDataException(InvalidState);
            return state;
        }

        public void Save(JournalState state)
        {
            bool replacing = File.Exists(path);
            if (replacing) ReadPrimary();
            else if (File.Exists(backupPath)) throw PrimaryError("找不到当前记录。");

            WriteAtomically(path, Encode(state), replacing, backupPath);
        }

        public void Export(string destination, JournalState state)
        {
            string fullPath = Path.GetFullPath(destination);
            if (string.Equals(fullPath, path, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fullPath, backupPath, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("请选择其他保存位置，避免覆盖当前记录或备份。");
            }

            WriteAtomically(fullPath, Encode(state), File.Exists(fullPath), null);
        }

        private JournalState ReadPrimary()
        {
            try { return ReadFile(path); }
            catch (InvalidDataException error) { throw PrimaryError("无法读取当前记录。", error); }
        }

        private InvalidDataException PrimaryError(string message, Exception inner = null)
        {
            message += "\n当前记录：" + path;
            if (File.Exists(backupPath))
            {
                message += "\n请保留现有文件，确认备份后将它复制为当前记录。\n备份：" + backupPath;
            }
            return new InvalidDataException(message, inner);
        }

        private static byte[] Encode(JournalState state)
        {
            if (!IsValid(state)) throw new InvalidDataException(InvalidState);
            return Utf8.GetBytes(Serializer().Serialize(state));
        }

        private static void WriteAtomically(string destination, byte[] bytes, bool replacing, string backup)
        {
            string directory = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(directory);
            string temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (replacing) File.Replace(temporaryPath, destination, backup);
                else File.Move(temporaryPath, destination);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        }

        private static bool IsValid(JournalState state)
        {
            if (state == null || state.entries == null || state.notes == null) return false;

            long lastEnd = long.MinValue;
            for (int i = 0; i < state.entries.Count; i++)
            {
                JournalEntry entry = state.entries[i];
                if (!IsValidEntry(entry, i + 1, lastEnd) || !entry.end.HasValue || !Journal.IsTimestamp(entry.end.Value) || entry.end < entry.start)
                {
                    return false;
                }
                lastEnd = entry.end.Value;
            }
            if (state.active != null && (!IsValidEntry(state.active, state.entries.Count + 1, lastEnd) || state.active.end.HasValue || state.pendingStart.HasValue))
            {
                return false;
            }
            if (state.pendingStart.HasValue && (!Journal.IsTimestamp(state.pendingStart.Value) || state.pendingStart.Value < lastEnd))
            {
                return false;
            }
            foreach (var note in state.notes)
            {
                DateTime date;
                if (note.Value == null || !DateTime.TryParseExact(note.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsValidEntry(JournalEntry entry, int id, long since)
        {
            if (entry == null || entry.id != id || string.IsNullOrWhiteSpace(entry.title) ||
                !Journal.IsTimestamp(entry.start) || entry.start < since || entry.subevents == null)
            {
                return false;
            }

            long childStartFloor = entry.start;
            for (int index = 0; index < entry.subevents.Count; index++)
            {
                JournalSubevent child = entry.subevents[index];
                if (child == null || string.IsNullOrWhiteSpace(child.title) ||
                    !Journal.IsTimestamp(child.start) || child.start < childStartFloor)
                {
                    return false;
                }
                if (!child.end.HasValue)
                {
                    return !entry.end.HasValue && index == entry.subevents.Count - 1;
                }

                long childEnd = child.end.Value;
                if (!Journal.IsTimestamp(childEnd) || childEnd < child.start || childEnd > entry.end)
                {
                    return false;
                }
                childStartFloor = childEnd;
            }
            return true;
        }
    }
}
