using System;

namespace AirportBoards
{
    internal sealed class PlaybackCadence
    {
        private int pageSeconds, languageSeconds;
        private DateTimeOffset pageDue, languageDue;

        internal bool Active { get { return pageSeconds != 0 || languageSeconds != 0; } }

        internal void Configure(int page, int language)
        {
            pageSeconds = page;
            languageSeconds = language;
            Reset();
        }

        internal void Reset()
        {
            ResetPage();
            ResetLanguage();
        }

        internal void ResetPage() { pageDue = DateTimeOffset.MinValue; }
        internal void ResetLanguage() { languageDue = DateTimeOffset.MinValue; }

        internal void Tick(DateTimeOffset now, bool hasFlights, TimeSpan defaultLanguage, int languages,
            Action turn, Action translate)
        {
            if (!hasFlights)
            {
                Reset();
                return;
            }
            var pageInterval = pageSeconds == 0 ? TimeSpan.FromTicks(defaultLanguage.Ticks * languages) : TimeSpan.FromSeconds(pageSeconds);
            var languageInterval = languageSeconds == 0 ? defaultLanguage : TimeSpan.FromSeconds(languageSeconds);
            Advance(ref pageDue, now, pageInterval, turn);
            Advance(ref languageDue, now, languageInterval, translate);
        }

        private static void Advance(ref DateTimeOffset due, DateTimeOffset now, TimeSpan interval, Action advance)
        {
            if (due == DateTimeOffset.MinValue) due = now.Add(interval);
            else if (now >= due)
            {
                advance();
                due = now.Add(interval);
            }
        }
    }
}
