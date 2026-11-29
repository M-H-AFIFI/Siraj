using Microsoft.UI.Dispatching;
using Siraj.Core.Hijri;
using Siraj.Core.Places;
using Siraj.Core.Prayer;
using Siraj.Core.Settings;

namespace Siraj.App.Services;

internal sealed class PrayerClock
{
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _timer;
    private int _secondSubscribers;
    private DateTimeOffset _lastCompute;
    private long _lastMinute = -1;

    public TimeSpan PreviewOffset { get; set; }

    public DateTimeOffset Now => DateTimeOffset.Now + PreviewOffset;

    public Place? Place { get; private set; }
    public PrayerDay? Day { get; private set; }
    public PrayerState? State { get; private set; }
    public HijriDay Hijri { get; private set; }

    public event Action? DayChanged;

    public event Action? Tick;

    public PrayerClock(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _timer = dispatcher.CreateTimer();
        _timer.Tick += (_, _) => OnTick();
        App.Settings.Changed += (old, updated) =>
        {
            if (old.Location != updated.Location || old.Calculation != updated.Calculation ||
                !OffsetsEqual(old.MinuteOffsets, updated.MinuteOffsets) ||
                old.HijriMethod != updated.HijriMethod || old.HijriAdjustment != updated.HijriAdjustment)
                dispatcher.TryEnqueue(Recompute);
        };
        Recompute();
        Schedule();
    }

    private static bool OffsetsEqual(Dictionary<string, int> a, Dictionary<string, int> b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Count != b.Count) return false;
        foreach (var (k, v) in a)
            if (!b.TryGetValue(k, out int other) || other != v) return false;
        return true;
    }

    public IDisposable SubscribeSeconds()
    {
        _secondSubscribers++;
        Schedule();
        return new Release(this);
    }

    private sealed class Release(PrayerClock clock) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            if (clock._dispatcher.HasThreadAccess)
                clock.UnsubscribeSeconds();
            else
                clock._dispatcher.TryEnqueue(clock.UnsubscribeSeconds);
        }
    }

    private void UnsubscribeSeconds()
    {
        if (_secondSubscribers > 0) _secondSubscribers--;
        Schedule();
    }

    private void Schedule()
    {
        _timer.Stop();
        var now = Now;
        if (_secondSubscribers > 0)
        {
            // Align ticks to the second boundary so countdowns do not repeat a second.
            int ms = 1000 - now.Millisecond + 5;
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(ms, 15, 1050));
        }
        else
        {
            // Wake on the minute boundary (or an earlier prayer/iqama transition) when no view needs 1s updates.
            double secs = 60 - now.Second - now.Millisecond / 1000.0 + 0.05;
            if (State is PrayerState.UpcomingAzan u)
            {
                double untilAzan = (u.Prayer.Time - now).TotalSeconds + 0.05;
                if (untilAzan > 0.05 && untilAzan < secs) secs = untilAzan;
            }
            else if (State is PrayerState.WaitingForIqama w)
            {
                double untilIqama = (w.IqamaTime - now).TotalSeconds + 0.05;
                if (untilIqama > 0.05 && untilIqama < secs) secs = untilIqama;
            }
            _timer.Interval = TimeSpan.FromSeconds(Math.Clamp(secs, 0.2, 61));
        }
        _timer.IsRepeating = false;
        _timer.Start();
    }

    private void OnTick()
    {
        var now = Now;
        if (Day == null || Place == null)
        {
            Recompute();
        }
        else
        {
            var state = PrayerState.At(Day, now);
            long minute = now.ToUnixTimeSeconds() / 60;
            // Recompute on date rollover or prayer-window transitions, throttled to once per 5 seconds.
            bool stale = Place.Today(now) != Day.Date || state == null ||
                         (State is PrayerState.InPrayer && state is PrayerState.UpcomingAzan) ||
                         (State is PrayerState.UpcomingAzan u && now >= u.Prayer.Time);
            if ((stale || minute != _lastMinute) && now - _lastCompute > TimeSpan.FromSeconds(5)) Recompute();
            else State = state;
            _lastMinute = minute;
        }
        Tick?.Invoke();
        Schedule();
    }

    public void Recompute()
    {
        var settings = App.Settings.Current;
        var now = Now;
        _lastCompute = now;
        Place = settings.Location;
        if (Place == null)
        {
            Day = null;
            State = null;
            DayChanged?.Invoke();
            return;
        }
        var day = PrayerCalculator.Today(Place, settings.Calculation, now);
        var calendar = HijriCalendars.ForSettings(Place.Country, settings.HijriMethod, settings.HijriAdjustment);
        // Precompute Hijri year tables off the UI thread on first selection.
        if (!ReferenceEquals(calendar, HijriCalendars.Current))
            Task.Run(() => HijriCalendars.Select(calendar, day.Date)).ContinueWith(_ => App.Dispatcher.TryEnqueue(() =>
            {
                Hijri = calendar.ToHijri(Place?.Today(Now) ?? day.Date);
                DayChanged?.Invoke();
            }));
        bool changed = Day == null || Day.Date != day.Date || !Day.Times.SequenceEqual(day.Times) || Day.Place != day.Place;
        Day = day;
        State = PrayerState.At(day, now);
        Hijri = HijriCalendars.Current.ToHijri(day.Date);
        if (changed) DayChanged?.Invoke();
    }

    public PrayerTime? Focus => State?.Prayer ?? Day?.Next;
}
