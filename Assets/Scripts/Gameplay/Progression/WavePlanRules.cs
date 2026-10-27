namespace Gameplay.Progression
{
    public enum WaveKind : byte
    {
        Normal = 0,
        MiniBoss = 1,
        Boss = 2
    }

    /// <summary>
    /// The fixed 20-wave structure of one run. Spawn counts and stats live in data (MatchConfig);
    /// this only encodes which waves are boss waves so configs can be validated against the design.
    /// </summary>
    public static class WavePlanRules
    {
        public const int WaveCount = 20;
        public const int FinalWave = 20;

        public static WaveKind GetExpectedKind(int waveNumber)
        {
            switch (waveNumber)
            {
                case 5:
                case 15:
                    return WaveKind.MiniBoss;
                case 10:
                case 20:
                    return WaveKind.Boss;
                default:
                    return WaveKind.Normal;
            }
        }

        /// <summary>Waves 16–19 must contain Elite enemies.</summary>
        public static bool RequiresElites(int waveNumber)
        {
            return waveNumber >= 16 && waveNumber <= 19;
        }

        public static bool IsFinalWave(int waveNumber)
        {
            return waveNumber >= FinalWave;
        }
    }
}
