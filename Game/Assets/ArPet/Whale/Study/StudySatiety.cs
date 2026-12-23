// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Globalization;

namespace ArPet.Whale {
    // One point = 600 units. Carry fractional digestion through every save
    // instead of rounding a newly opened session up to the nearest point.
    internal sealed class StudySatiety {
        const int Unit = 600, Capacity = 100 * Unit, AwayMinimum = 15 * Unit;
        const long LastUtc = 253402300799; // Last Unix second in DateTimeOffset.
        const int Initial = 55;
        int units = Initial * Unit;
        long lastUtc;
        double lastSecond;
        static readonly CultureInfo Format = CultureInfo.InvariantCulture;

        internal int Value => (units + Unit - 1) / Unit;
        internal bool Hungry => Value <= 25;
        internal string Name => Hungry ? "想吃米饭" : Value <= 45 ? "有点饿" :
            Value <= 70 ? "还能吃点" : Value < 100 ? "刚刚好" : "吃饱了";

        internal static int Portion(string id) => id switch {
            "rice" => 15, "food0" => 6, "food1" => 10, "food2" => 8, "food3" => 4,
            _ => 0
        };
        internal int Eat(string id) {
            int before = Value, amount = Portion(id);
            // Extra offers can finish the animation and free the bowl.
            // Don't bank food, affection or a refreshed timer at capacity.
            if (amount == 0 || before == 100) return 0;
            units = Math.Min(Capacity, units + amount * Unit);
            return Value - before;
        }

        static int Away(int amount, long seconds) {
            if (seconds <= 0 || amount <= AwayMinimum) return amount;
            return amount - (int)Math.Min(seconds, amount - AwayMinimum);
        }
        internal void Restore(string data, long utc, double now) {
            units = Initial * Unit;
            lastUtc = utc;
            lastSecond = now;
            if (string.IsNullOrEmpty(data) || data.Length > 20) return;
            int at = data.IndexOf('|');
            if (at < 1 || !int.TryParse(data.Substring(0,at), NumberStyles.None, Format, out int amount) ||
                amount < 0 || amount > Capacity ||
                !long.TryParse(data.Substring(at+1), NumberStyles.None, Format, out long stamp) ||
                stamp <= 0 || stamp > LastUtc) return;
            // Never count an offline interval twice after the PC clock moved
            // backward. In play, only the monotonic clock drives digestion.
            lastUtc = Math.Max(stamp, utc);
            units = Away(amount, utc-stamp);
        }
        internal string Save(long utc) {
            lastUtc = Math.Max(lastUtc, utc);
            return units.ToString(Format) + "|" + lastUtc.ToString(Format);
        }
        internal void Observe(double now) {
            if (now < lastSecond + 1) return;
            double elapsed = Math.Floor(now - lastSecond);
            lastSecond += elapsed;
            // A suspended player may skip its pause callback. Treat a long
            // gap as time away, not an all-night active session.
            if (elapsed > 90) units = Away(units, (long)Math.Min(Capacity, elapsed));
            else units = Math.Max(0, units - 2 * (int)elapsed);
        }
    }
}
