using System;

namespace BMC.Lighting
{
    public static class DayClockMath
    {
        const int MinutesPerDay = 1440;

        public static float Advance(float seconds, float delta, float daySeconds, float maxStep)
        {
            if (delta <= 0f)
                return seconds;
            return (seconds + Math.Min(delta, maxStep)) % daySeconds;
        }

        public static int MinuteOfDay(float seconds, float daySeconds, int offsetMinutes)
        {
            int minute = (int)Math.Floor(seconds / daySeconds * MinutesPerDay) + offsetMinutes;
            return (minute % MinutesPerDay + MinutesPerDay) % MinutesPerDay;
        }

        public static int DialFrame(int minuteOfDay, int frames)
        {
            return Math.Max(0, Math.Min(frames - 1, minuteOfDay * frames / MinutesPerDay));
        }

        public static int Segment(float seconds, float daySeconds, int count)
        {
            return Math.Max(0, Math.Min(count - 1, (int)(seconds / (daySeconds / count))));
        }

        public static int PhaseStep<T>(float seconds, float daySeconds,
            System.Collections.Generic.IReadOnlyList<T> phases, float transitionSeconds, int steps)
        {
            int count = phases.Count;
            float segmentLength = daySeconds / count;
            int current = Segment(seconds, daySeconds, count);
            var comparer = System.Collections.Generic.EqualityComparer<T>.Default;
            int previous = 0;
            while (previous < count - 1 &&
                comparer.Equals(phases[(current - previous - 1 + count) % count], phases[current]))
                previous++;
            float elapsed = previous * segmentLength + (seconds - current * segmentLength);
            return Math.Max(1, Math.Min(steps, (int)(elapsed / (transitionSeconds / steps)) + 1));
        }
    }
}
