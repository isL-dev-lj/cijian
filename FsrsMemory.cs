using System;

// FSRS-6 memory model, default weights, target retention 0.90.
// https://open-spaced-repetition.github.io/ts-fsrs/guide/model/fsrs-6
// Group limits, rating input, and same-session retries are handled by GraduateSchedule.
internal sealed class FsrsMemory
{
    internal enum Rating { Again = 1, Hard, Good, Easy }
    private static readonly double[] Weights = {
        0.212, 1.2931, 2.3065, 8.2956, 6.4133, 0.8334, 3.0194, 0.001, 1.8722,
        0.1666, 0.796, 1.4835, 0.0614, 0.2629, 1.6483, 0.6014, 1.8729, 0.5425,
        0.0912, 0.0658, 0.1542
    };
    private static readonly double Factor = Round(Math.Pow(0.90, -1 / Weights[20]) - 1);
    internal readonly double Stability;
    internal readonly double Difficulty;

    internal FsrsMemory(double stability, double difficulty)
    {
        Stability = Limit(stability, 0.001, 36500);
        Difficulty = Limit(difficulty, 1, 10);
    }

    private static double Limit(double value, double minimum, double maximum)
    {
        return Math.Max(minimum, Math.Min(maximum, value));
    }

    private static double Round(double value)
    {
        return Math.Round(value, 8, MidpointRounding.AwayFromZero);
    }

    private static double InitialDifficulty(Rating rating)
    {
        return Round(Weights[4] - Math.Exp(Weights[5] * ((int)rating - 1)) + 1);
    }

    internal static FsrsMemory First(Rating rating)
    {
        return new FsrsMemory(Weights[(int)rating - 1], InitialDifficulty(rating));
    }

    internal FsrsMemory Review(int elapsedDays, Rating rating)
    {
        var w = Weights;
        double change = Round(-w[6] * ((int)rating - 3) * (10 - Difficulty) / 9);
        double nextDifficulty = Round(w[7] * InitialDifficulty(Rating.Easy) +
            (1 - w[7]) * (Difficulty + change));
        double nextStability;
        if (elapsedDays == 0)
        {
            double multiplier = Math.Pow(Stability, -w[19]) * Math.Exp(w[17] * ((int)rating - 3 + w[18]));
            nextStability = Stability * (rating == Rating.Again ? multiplier : Math.Max(1, multiplier));
        }
        else
        {
            double recall = Round(Math.Pow(1 + Factor * elapsedDays / Stability, -w[20]));
            if (rating == Rating.Again)
            {
                double lapseStability = w[11] * Math.Pow(Difficulty, -w[12]) *
                    (Math.Pow(Stability + 1, w[13]) - 1) * Math.Exp(w[14] * (1 - recall));
                nextStability = Math.Min(lapseStability, Stability * Math.Exp(-w[17] * w[18]));
            }
            else
            {
                double gradeMultiplier = rating == Rating.Hard ? w[15] : rating == Rating.Easy ? w[16] : 1;
                nextStability = Stability * (1 + Math.Exp(w[8]) * (11 - Difficulty) *
                    Math.Pow(Stability, -w[9]) * (Math.Exp(w[10] * (1 - recall)) - 1) * gradeMultiplier);
            }
        }
        return new FsrsMemory(Round(nextStability), nextDifficulty);
    }

    internal int IntervalDays()
    {
        // The stability is the interval at the configured 90% target.
        return Math.Max(1, (int)Math.Round(Stability, MidpointRounding.AwayFromZero));
    }
}
