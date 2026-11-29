using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

internal sealed class GraduateSchedule
{
    internal enum Recall { Remembered, Unsure, Forgotten }
    internal const int GroupLimit = 50;
    internal const int PoolMinimum = 30;
    internal const int PoolTarget = 40;
    internal const int RetryDelay = 3;
    private const int NoReviewDue = int.MaxValue;

    private sealed class Memory
    {
        internal int Due;
        internal int LastDay;
        internal int Streak;
        internal bool Familiar;
        internal bool LongRecall;
        internal FsrsMemory Model;
    }

    private readonly string[] ranked;
    private readonly Func<string, bool> studyFilter;
    private readonly Func<string, bool> isFamiliarInOtherMode;
    private readonly Dictionary<string, int> positions;
    private readonly Dictionary<string, Memory> memory = new Dictionary<string, Memory>();
    private readonly Dictionary<int, int> dailyAnswers = new Dictionary<int, int>();
    private readonly Dictionary<int, int> dailyRetries = new Dictionary<int, int>();
    private readonly List<string> pool = new List<string>();
    private readonly Dictionary<string, int> retries = new Dictionary<string, int>();
    private readonly List<string> reading = new List<string>();
    private readonly HashSet<string> readingIds = new HashSet<string>();
    private readonly HashSet<string> pendingReading = new HashSet<string>();
    private int readingToday;
    private int readingInGroup;
    private int day;
    private int turns;

    internal int Group { get; private set; }
    internal int Answered { get; private set; }
    internal int GroupRetries { get; private set; }
    internal bool GroupCountsKnown { get; private set; }
    internal bool Waiting { get; private set; }
    internal int PoolCount { get { return pool.Count + retries.Count; } }
    internal int FamiliarCount { get { return memory.Values.Count(item => item.Familiar) +
        (isFamiliarInOtherMode == null ? 0 : positions.Keys.Count(id => isFamiliarInOtherMode(id) &&
            (!memory.ContainsKey(id) || !memory[id].Familiar))); } }
    internal int ManuallyFamiliarCount { get { return memory.Values.Count(item => item.Due == NoReviewDue); } }
    internal int TotalCount { get { return positions.Count; } }
    internal int UnseenCount { get { return positions.Keys.Count(id => !memory.ContainsKey(id) && !IsExcluded(id)); } }
    internal int ReadingPending { get { return pendingReading.Count(id => !IsExcluded(id)); } }
    internal int ReadingInQueue { get { return pool.Count(readingIds.Contains) + retries.Keys.Count(readingIds.Contains); } }
    internal int RetryCount(DateTime date)
    {
        int count;
        return dailyRetries.TryGetValue(DayNumber(date), out count) ? count : 0;
    }
    internal int NewReadingAvailable(DateTime date)
    {
        int dailyBudget = 10 - (DayNumber(date) > day ? 0 : readingToday);
        int room = Math.Max(0, PoolTarget - DueCount(date));
        return Math.Min(Math.Min(dailyBudget, room), pendingReading.Count(id => !memory.ContainsKey(id) && !IsExcluded(id)));
    }
    internal int[] RecentAnswers(DateTime today)
    {
        int end = DayNumber(today);
        int first = dailyAnswers.Keys.DefaultIfEmpty(end + 1).Min();
        return Enumerable.Range(end - 6, 7).Select(date =>
        {
            int count;
            return dailyAnswers.TryGetValue(date, out count) ? count : date < first ? -1 : 0;
        }).ToArray();
    }
    internal int DueCount(DateTime today)
    {
        int at = Math.Max(day, DayNumber(today));
        return memory.Count(pair => pair.Value.Due <= at && !IsExcluded(pair.Key) &&
            (studyFilter == null || studyFilter(pair.Key)));
    }
    internal bool CanContinue { get { return Eligible() != null; } }
    internal string Current { get { return Waiting ? null : Eligible(); } }
    internal bool IsRetry { get { return Current != null && retries.ContainsKey(Current); } }
    internal bool IsRecall { get { return Current != null; } }

    internal GraduateSchedule(string[] rankedIds, DateTime today, Func<string, bool> studyFilter = null,
        Func<string, bool> isFamiliarInOtherMode = null)
    {
        ranked = rankedIds;
        this.studyFilter = studyFilter;
        this.isFamiliarInOtherMode = isFamiliarInOtherMode;
        positions = ranked.Select((id, index) => new { id, index })
            .ToDictionary(item => item.id, item => item.index);
        day = DayNumber(today);
        Group = 1;
        GroupCountsKnown = true;
    }

    private static int DayNumber(DateTime date) { return (int)(date.Date.Ticks / TimeSpan.TicksPerDay); }

    internal bool IsManuallyFamiliar(string id)
    {
        Memory item;
        return memory.TryGetValue(id, out item) && item.Due == NoReviewDue;
    }

    private bool IsExcluded(string id)
    {
        return IsManuallyFamiliar(id) || (isFamiliarInOtherMode != null && isFamiliarInOtherMode(id));
    }

    internal void RegisterReading(string id, bool prioritize)
    {
        if (!positions.ContainsKey(id)) positions.Add(id, positions.Count);
        if (readingIds.Add(id)) reading.Add(id);
        if (prioritize && !IsExcluded(id)) pendingReading.Add(id);
    }

    internal void ReplanReading(bool preserveCurrent)
    {
        string current = preserveCurrent && !IsRetry ? Current : null;
        Fill(Waiting ? PoolTarget : Math.Max(0, PoolTarget - Answered), current);
        if (!Waiting && !CanContinue) FinishGroupIfNeeded();
    }

    internal void ReplanFamiliar()
    {
        foreach (string id in retries.Keys.Where(IsExcluded).ToArray()) retries.Remove(id);
        ReplanReading(true);
    }

    internal void ReplanSupplement(string requested = null)
    {
        if (requested != null) RegisterReading(requested, true);
        pool.RemoveAll(id => !studyFilter(id));
        pendingReading.RemoveWhere(id => !studyFilter(id));
        foreach (string id in retries.Keys.Where(id => !studyFilter(id)).ToArray()) retries.Remove(id);
        if (Answered == 0) Waiting = false;
        ReplanReading(true);
    }

    internal void Initialize(IEnumerable<string> completed, IEnumerable<string> upcoming, int legacyGroup)
    {
        Group = Math.Max(1, legacyGroup);
        int seen = 0;
        foreach (string id in completed.Where(KnownId).Distinct())
        {
            memory[id] = new Memory { LastDay = day - 1, Due = day + 1 + seen / PoolTarget % 14 };
            seen++;
        }
        pool.AddRange(upcoming.Where(id => KnownId(id) && !IsExcluded(id)).Distinct().Take(GroupLimit));
        foreach (string id in pool)
        {
            Memory existing;
            if (memory.TryGetValue(id, out existing)) existing.Due = day;
        }
        if (pool.Count < PoolMinimum) Fill(PoolTarget, null, pool.ToArray());
        Waiting = !CanContinue;
    }

    internal void RestoreLegacyHint(string id)
    {
        if (!KnownId(id) || IsExcluded(id)) return;
        if (!memory.ContainsKey(id))
            memory[id] = new Memory { LastDay = day - 1 };
        memory[id].Due = day;
        if (!pool.Contains(id) && pool.Count < GroupLimit) pool.Insert(0, id);
    }

    internal IEnumerable<string> Preview(int count)
    {
        string current = Current;
        if (current == null) return Enumerable.Empty<string>();
        return ReadyRetries().Concat(pool).Where(id => id != current).Take(count);
    }

    internal bool Refresh(DateTime today)
    {
        int actualDay = DayNumber(today);
        if (actualDay <= day) return false;
        day = actualDay;
        retries.Clear();
        readingToday = 0;
        Fill(Waiting ? PoolTarget : Math.Max(0, PoolTarget - Answered));
        if (!CanContinue) Waiting = true;
        return true;
    }

    internal bool Continue()
    {
        if (!Waiting) return false;
        readingInGroup = 0;
        Fill(PoolTarget);
        if (!Waiting || !CanContinue) return false;
        Waiting = false;
        Answered = 0;
        GroupRetries = 0;
        GroupCountsKnown = true;
        Group++;
        return true;
    }

    internal bool Answer(Recall recall, bool markFamiliar = false)
    {
        string id = Current;
        if (id == null) return false;
        bool retry = retries.Remove(id);
        pool.Remove(id);
        turns++;
        Answered++;
        if (retry)
        {
            GroupRetries++;
            int count;
            dailyRetries.TryGetValue(day, out count);
            dailyRetries[day] = count + 1;
            if (!markFamiliar)
            {
                FinishGroupIfNeeded();
                return true;
            }
        }

        Memory item;
        bool seen = memory.TryGetValue(id, out item);
        bool extraReading = pendingReading.Remove(id);
        if (extraReading && (!seen || item.Due > day))
        {
            readingInGroup++;
            if (!seen) readingToday++;
        }
        if (!seen)
        {
            item = new Memory { LastDay = day };
            memory.Add(id, item);
        }

        if (markFamiliar)
        {
            item.Familiar = true;
            item.Due = NoReviewDue;
        }
        else
        {
            int elapsed = Math.Max(0, day - item.LastDay);
            int count;
            dailyAnswers.TryGetValue(day, out count);
            dailyAnswers[day] = count + 1;
            var rating = recall == Recall.Forgotten ? FsrsMemory.Rating.Again :
                recall == Recall.Unsure ? FsrsMemory.Rating.Hard : FsrsMemory.Rating.Good;
            bool keepEarlyDue = extraReading && seen && item.Due > day && recall == Recall.Remembered;
            if (seen && item.Model == null)
                item.Model = new FsrsMemory(Math.Max(1, item.Due - item.LastDay),
                    FsrsMemory.First(FsrsMemory.Rating.Good).Difficulty);
            item.Model = seen ? item.Model.Review(elapsed, rating) : FsrsMemory.First(rating);
            item.LastDay = day;
            if (!keepEarlyDue) item.Due = day + item.Model.IntervalDays();
            if (rating == FsrsMemory.Rating.Again)
            {
                item.Familiar = false;
                item.Streak = 0;
                item.LongRecall = false;
                retries[id] = turns + RetryDelay;
            }
            else if (seen && elapsed > 0)
            {
                item.Streak++;
                item.LongRecall |= elapsed >= 7;
                if (item.Streak >= 2 && item.LongRecall) item.Familiar = true;
            }
        }
        FinishGroupIfNeeded();
        return true;
    }

    private void FinishGroupIfNeeded()
    {
        if (Answered >= GroupLimit || !CanContinue)
        {
            Waiting = true;
            readingInGroup = 0;
            Fill(PoolTarget);
        }
    }

    private void Fill(int target, string keep = null, IEnumerable<string> legacy = null)
    {
        int capacity = Math.Max(0, target - retries.Count);
        var used = new HashSet<string>(retries.Keys);
        var due = DueWords().Where(id => !used.Contains(id) && id != keep).ToArray();
        pool.Clear();
        if (capacity > 0 && keep != null && used.Add(keep)) pool.Add(keep);
        int roomForNew = Math.Max(0, capacity - pool.Count - due.Length);
        int newSlots = 10 - readingToday;
        bool keepNewReading = pool.Count > 0 && pendingReading.Contains(keep) && !memory.ContainsKey(keep);
        int prioritySlots = 8 - readingInGroup - (keepNewReading ? 1 : 0);
        if (keepNewReading) newSlots--;
        int dueReading = 0;
        var selected = new List<string>();
        foreach (string id in reading.Where(pendingReading.Contains))
        {
            if ((studyFilter == null && selected.Count >= prioritySlots) || selected.Count >= capacity - pool.Count) break;
            if (used.Contains(id) || IsExcluded(id)) continue;
            Memory item;
            bool seen = memory.TryGetValue(id, out item);
            if (seen && item.Due <= day)
            {
                if (studyFilter == null && dueReading >= 2 && roomForNew == 0) continue;
                dueReading++;
            }
            else
            {
                if (roomForNew == 0 || (studyFilter == null && !seen && newSlots <= 0)) continue;
                roomForNew--;
                if (!seen) newSlots--;
            }
            used.Add(id);
            selected.Add(id);
        }
        int firstFree = pool.Count;
        var ordinary = due.Concat(legacy ?? Enumerable.Empty<string>())
            .Concat(ranked.Where(id => !memory.ContainsKey(id) && !pendingReading.Contains(id) &&
                (studyFilter == null || studyFilter(id))));
        pool.AddRange(ordinary.Where(id => !IsExcluded(id) && used.Add(id)).Take(capacity - pool.Count - selected.Count));
        for (int i = 0; i < selected.Count; i++)
            pool.Insert(Math.Min(firstFree + 4 * i, pool.Count), selected[i]);
    }

    private IEnumerable<string> DueWords()
    {
        return memory.Where(pair => pair.Value.Due <= day && !IsExcluded(pair.Key) &&
            (studyFilter == null || studyFilter(pair.Key)))
            .OrderBy(pair => pair.Value.Due).ThenBy(pair => positions[pair.Key]).Select(pair => pair.Key);
    }

    private IEnumerable<string> ReadyRetries()
    {
        return retries.Where(pair => pair.Value <= turns)
            .OrderBy(pair => pair.Value).ThenBy(pair => positions[pair.Key]).Select(pair => pair.Key);
    }

    private string Eligible() { return ReadyRetries().FirstOrDefault(id => !IsExcluded(id)) ??
        pool.FirstOrDefault(id => !IsExcluded(id)); }

    private bool KnownId(string id) { return id != null && positions.ContainsKey(id); }

    internal string Serialize()
    {
        string ordinary = string.Join("|", new[] { day.ToString(), turns.ToString(), Group.ToString(), Answered.ToString(),
            Waiting ? "1" : "0", string.Join(",", pool),
            string.Join(",", retries.Select(pair => pair.Key + ":" + pair.Value)),
            string.Join(",", memory.Select(pair => pair.Key + ":" + pair.Value.Due + ":" + pair.Value.LastDay +
                ":0:" + pair.Value.Streak + ":" + (pair.Value.Familiar ? "1" : "0"))),
            string.Join(",", dailyAnswers.OrderBy(pair => pair.Key).Select(pair => pair.Key + ":" + pair.Value)) });
        return ordinary + "|" + string.Join(",", reading.Where(pendingReading.Contains)) +
            "|" + readingToday + "|" + readingInGroup + "|" +
            string.Join(",", memory.Where(pair => pair.Value.Model != null).Select(pair =>
                pair.Key + ":" + pair.Value.Model.Stability.ToString("R", CultureInfo.InvariantCulture) + ":" +
                pair.Value.Model.Difficulty.ToString("R", CultureInfo.InvariantCulture) + ":" +
                (pair.Value.LongRecall ? "1" : "0"))) + "|" +
            string.Join(",", dailyRetries.OrderBy(pair => pair.Key).Select(pair => pair.Key + ":" + pair.Value)) +
            "|" + (GroupCountsKnown ? GroupRetries.ToString() : "");
    }

    internal bool Restore(string saved)
    {
        var fields = saved.Split('|');
        int savedDay, savedTurns, savedGroup, savedAnswered;
        if ((fields.Length != 8 && fields.Length != 9 && fields.Length != 12 && fields.Length != 14 && fields.Length != 15) ||
            !int.TryParse(fields[0], out savedDay) || savedDay < 1 ||
            !int.TryParse(fields[1], out savedTurns) || savedTurns < 0 ||
            !int.TryParse(fields[2], out savedGroup) || savedGroup < 1 ||
            !int.TryParse(fields[3], out savedAnswered) || savedAnswered < 0 || savedAnswered > GroupLimit)
            return false;

        day = savedDay;
        turns = savedTurns;
        Group = savedGroup;
        Answered = savedAnswered;
        int groupRetries = 0;
        GroupCountsKnown = fields.Length == 15 && int.TryParse(fields[14], out groupRetries) &&
            groupRetries >= 0 && groupRetries <= Answered;
        GroupRetries = GroupCountsKnown ? groupRetries : 0;
        if (Answered == 0) GroupCountsKnown = true;
        Waiting = fields[4] == "1";
        memory.Clear();
        dailyAnswers.Clear();
        dailyRetries.Clear();
        retries.Clear();
        pool.Clear();
        foreach (string row in fields[7].Split(','))
        {
            var part = row.Split(':');
            int due, last, streak;
            if (part.Length == 6 && KnownId(part[0]) && int.TryParse(part[1], out due) &&
                int.TryParse(part[2], out last) && int.TryParse(part[4], out streak) && streak >= 0)
                memory[part[0]] = new Memory { Due = due, LastDay = last,
                    Streak = fields.Length >= 14 ? streak : 0, Familiar = part[5] == "1" };
        }
        foreach (string row in fields[6].Split(','))
        {
            var part = row.Split(':');
            int ready;
            if (part.Length == 2 && memory.ContainsKey(part[0]) && !IsExcluded(part[0]) &&
                int.TryParse(part[1], out ready) && ready >= 0)
                retries[part[0]] = ready;
        }
        pool.AddRange(fields[5].Split(',').Where(id => KnownId(id) && !IsExcluded(id) && !retries.ContainsKey(id))
            .Distinct().Take(Math.Max(0, GroupLimit - retries.Count)));
        if (fields.Length >= 9) RestoreCounts(fields[8], dailyAnswers);
        if (fields.Length >= 14)
        {
            RestoreCounts(fields[13], dailyRetries);
            foreach (string row in fields[12].Split(','))
            {
                var part = row.Split(':');
                Memory item;
                double stability, difficulty;
                if (part.Length != 4 || !memory.TryGetValue(part[0], out item) ||
                    !double.TryParse(part[1], NumberStyles.Float, CultureInfo.InvariantCulture, out stability) ||
                    !double.TryParse(part[2], NumberStyles.Float, CultureInfo.InvariantCulture, out difficulty) ||
                    !(stability >= 0.001 && stability <= 36500 && difficulty >= 1 && difficulty <= 10)) continue;
                item.Model = new FsrsMemory(stability, difficulty);
                item.LongRecall = part[3] == "1";
            }
        }
        pendingReading.Clear();
        readingToday = readingInGroup = 0;
        if (fields.Length >= 12)
        {
            pendingReading.UnionWith(fields[9].Split(',').Where(readingIds.Contains));
            int count;
            if (int.TryParse(fields[10], out count)) readingToday = Math.Min(10, Math.Max(0, count));
            if (int.TryParse(fields[11], out count)) readingInGroup = Math.Min(8, Math.Max(0, count));
        }
        if (!CanContinue)
        {
            Fill(Waiting ? PoolTarget : Math.Max(0, PoolTarget - Answered));
            if (Answered > 0 || !CanContinue) Waiting = true;
        }
        return true;
    }

    private void RestoreCounts(string field, Dictionary<int, int> counts)
    {
        foreach (string row in field.Split(','))
        {
            string[] pair = row.Split(':');
            int date, count;
            if (pair.Length == 2 && int.TryParse(pair[0], out date) && date > 0 && date <= day &&
                int.TryParse(pair[1], out count) && count > 0)
                counts[date] = count;
        }
    }

    internal static int TestReadingQuota()
    {
        var now = new DateTime(2026, 1, 1);
        var ordinary = Enumerable.Range(0, 100).Select(index => "ordinary" + index).ToArray();
        var reading = Enumerable.Range(0, 12).Select(index => "reading" + index).ToArray();
        var schedule = new GraduateSchedule(ordinary, now);
        schedule.Initialize(new string[0], new string[0], 1);
        foreach (string id in reading) schedule.RegisterReading(id, true);
        schedule.ReplanReading(false);
        if (schedule.Current != reading[0] || schedule.PoolCount != 40 || schedule.ReadingInQueue != 8 ||
            schedule.Preview(50).Count(reading.Contains) != 7) return 101;
        while (!schedule.Waiting) schedule.Answer(Recall.Remembered);
        var resumed = new GraduateSchedule(ordinary, now);
        foreach (string id in reading) resumed.RegisterReading(id, false);
        if (!resumed.Restore(schedule.Serialize()) || resumed.ReadingPending != 4 ||
            !resumed.Continue() || resumed.Preview(50).Count(reading.Contains) != 1) return 102;
        while (!resumed.Waiting) resumed.Answer(Recall.Remembered);
        if (resumed.ReadingPending != 2 || resumed.NewReadingAvailable(now) != 0) return 103;
        resumed.Refresh(now.AddDays(1));
        if (!resumed.Continue() || resumed.Current != reading[10]) return 104;
        return 0;
    }

    internal static int TestLegacyMigration()
    {
        var start = new DateTime(2026, 1, 1);
        int date = DayNumber(start);
        var ids = Enumerable.Range(0, 100).Select(index => "old" + index).ToArray();
        var reading = new[] { "reading1", "reading2" };
        string rows = string.Join(",", ids.Take(60).Select((id, index) =>
            id + ":" + (date + 2) + ":" + (date - 12) + ":3:4:" + (index == 0 ? "1" : "0")));
        string snapshot = date + "|0|4|0|1|||"+ rows + "||" + string.Join(",", reading) + "|0|0";
        var schedule = new GraduateSchedule(ids, start);
        foreach (string id in reading) schedule.RegisterReading(id, false);
        if (!schedule.Restore(snapshot) || schedule.FamiliarCount != 1 || schedule.ReadingPending != 2 ||
            schedule.DueCount(start) != 0 || schedule.DueCount(start.AddDays(2)) != 60 ||
            schedule.memory[ids[0]].Model != null) return 111;
        if (!schedule.Refresh(start.AddDays(2)) || !schedule.Continue() || schedule.PoolCount != 40 ||
            schedule.Current != ids[0] || schedule.Preview(39).Any(id => !schedule.memory.ContainsKey(id)) ||
            schedule.NewReadingAvailable(start.AddDays(2)) != 0) return 112;
        if (!schedule.Answer(Recall.Remembered) || schedule.memory[ids[1]].Due != date + 2 ||
            schedule.memory[ids[0]].Model == null || schedule.memory[ids[0]].Due <= date + 2) return 113;
        int reviewed = schedule.memory[ids[0]].Due;
        var resumed = new GraduateSchedule(ids, start.AddDays(2));
        foreach (string id in reading) resumed.RegisterReading(id, false);
        if (!resumed.Restore(schedule.Serialize()) || resumed.memory[ids[0]].Due != reviewed ||
            resumed.memory[ids[0]].Model.Stability != schedule.memory[ids[0]].Model.Stability) return 114;
        while (!resumed.Waiting) resumed.Answer(Recall.Remembered);
        if (!resumed.Continue() || !reading.Contains(resumed.Current) || resumed.PoolCount != 40) return 115;
        return 0;
    }

    internal static int SelfTest()
    {
        var now = new DateTime(2026, 1, 1);
        var ids = Enumerable.Range(0, 100).Select(i => "word" + i).ToArray();
        var pool = new GraduateSchedule(ids, now);
        pool.Initialize(new string[0], new string[0], 1);
        if (pool.PoolCount != 40 || pool.Current != ids[0] || !pool.Answer(Recall.Forgotten)) return 71;
        for (int i = 1; i <= 3; i++)
        {
            if (pool.Current != ids[i] || pool.IsRetry || !pool.Answer(Recall.Remembered)) return 72;
        }
        if (pool.Current != ids[0] || !pool.IsRetry || !pool.Answer(Recall.Forgotten) ||
            pool.Current != ids[4]) return 73;
        var restored = new GraduateSchedule(ids, now);
        if (!restored.Restore(pool.Serialize()) || restored.Answered != 5 ||
            restored.Current != ids[4] || restored.PoolCount != 36) return 74;
        if (restored.RecentAnswers(now)[6] != 4 || restored.RetryCount(now) != 1 || restored.RecentAnswers(now)[5] != -1 ||
            restored.RecentAnswers(now.AddDays(1))[6] != 0) return 98;
        var legacy = new GraduateSchedule(ids, now);
        if (!legacy.Restore(string.Join("|", pool.Serialize().Split('|').Take(8))) ||
            legacy.Current != ids[4] || legacy.RecentAnswers(now).Any(count => count >= 0)) return 99;
        while (!restored.Waiting)
        {
            if (!restored.Answer(Recall.Remembered)) return 75;
        }
        if (restored.PoolCount != 40 || restored.Answered != 41 || restored.Current != null ||
            !restored.GroupCountsKnown || restored.GroupRetries != 1) return 76;
        if (!restored.Continue() || restored.Group != 2 || restored.Current != ids[40] ||
            restored.GroupRetries != 0) return 77;
        if (!restored.Refresh(now.AddDays(1)) || restored.Current != ids[0] || !restored.IsRecall) return 78;

        var limited = new GraduateSchedule(ids, now);
        limited.Initialize(new string[0], new string[0], 1);
        for (int i = 0; i < GroupLimit; i++)
        {
            if (!limited.Answer(Recall.Forgotten)) return 79;
        }
        if (!limited.Waiting || limited.Answered != 50 || limited.PoolCount != 40) return 80;

        var recall = new GraduateSchedule(new[] { "word" }, now);
        recall.Initialize(new string[0], new string[0], 1);
        recall.Answer(Recall.Remembered);
        if (recall.memory["word"].Due != DayNumber(now.AddDays(2)) || recall.FamiliarCount != 0) return 85;
        if (!recall.Refresh(now.AddDays(7)) || !recall.Continue() || !recall.IsRecall ||
            !recall.Answer(Recall.Remembered) || recall.FamiliarCount != 0) return 86;
        DateTime second = now.AddDays(7).AddDays(recall.memory["word"].Model.IntervalDays());
        if (!recall.Refresh(second) || !recall.Continue() || !recall.Answer(Recall.Unsure) ||
            recall.FamiliarCount != 1) return 87;
        if (!recall.Refresh(second.AddDays(recall.memory["word"].Model.IntervalDays())) ||
            !recall.Continue() || !recall.Answer(Recall.Forgotten) || recall.FamiliarCount != 0) return 88;

        var familiar = new GraduateSchedule(new[] { "word" }, now);
        familiar.Initialize(new string[0], new string[0], 1);
        if (!familiar.Answer(Recall.Remembered, true) || familiar.FamiliarCount != 1 || familiar.CanContinue) return 89;
        var restarted = new GraduateSchedule(new[] { "word" }, now);
        if (!restarted.Restore(familiar.Serialize()) || !restarted.IsManuallyFamiliar("word") ||
            !restarted.Refresh(now.AddYears(1))) return 90;
        restarted.RegisterReading("word", true);
        restarted.ReplanReading(false);
        if (restarted.ReadingPending != 0 || restarted.DueCount(now.AddYears(1)) != 0 ||
            restarted.Continue()) return 91;

        // Both ratings start from the exact same persisted review state.
        var practiced = new GraduateSchedule(new[] { "word" }, now);
        practiced.Initialize(new string[0], new string[0], 1);
        if (!practiced.Answer(Recall.Remembered) || !practiced.Refresh(now.AddDays(14))) return 93;
        var unsure = new GraduateSchedule(new[] { "word" }, now);
        var forgotten = new GraduateSchedule(new[] { "word" }, now);
        string snapshot = practiced.Serialize();
        if (!unsure.Restore(snapshot) || !forgotten.Restore(snapshot) ||
            !unsure.Continue() || !forgotten.Continue()) return 95;
        if (!unsure.Answer(Recall.Unsure) || !forgotten.Answer(Recall.Forgotten) ||
            unsure.PoolCount != 0 || forgotten.PoolCount != 1) return 96;
        if (unsure.memory["word"].Due <= forgotten.memory["word"].Due ||
            forgotten.FamiliarCount != 0 || unsure.UnseenCount != 0) return 97;
        return 0;
    }
}
