using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Combat
{
    public enum SpawnGate : byte
    {
        North = 0,
        East = 1,
        South = 2,
        West = 3
    }

    /// <summary>
    /// The four enemy gates around the core. A run opens one gate per player (1..4), stored as a
    /// bitmask where bit i is <see cref="SpawnGate"/> i.
    /// </summary>
    public static class SpawnGateRules
    {
        public const int GateCount = 4;

        public static int PickGates(int playerCount, System.Random random)
        {
            int wanted = Mathf.Clamp(playerCount, 1, GateCount);
            int mask = 0;
            for (int picked = 0; picked < wanted; picked++)
            {
                // Pick the n-th still-closed gate so every pick is distinct.
                int skip = random.Next(GateCount - picked);
                for (int gate = 0; gate < GateCount; gate++)
                {
                    if ((mask & (1 << gate)) != 0)
                        continue;

                    if (skip-- == 0)
                    {
                        mask |= 1 << gate;
                        break;
                    }
                }
            }

            return mask;
        }

        public static int CountGates(int mask)
        {
            int count = 0;
            for (int gate = 0; gate < GateCount; gate++)
            {
                if ((mask & (1 << gate)) != 0)
                    count++;
            }

            return count;
        }

        public static void GetGates(int mask, List<SpawnGate> results)
        {
            results.Clear();
            for (int gate = 0; gate < GateCount; gate++)
            {
                if ((mask & (1 << gate)) != 0)
                    results.Add((SpawnGate)gate);
            }
        }

        public static Vector2 GetGatePosition(SpawnGate gate, Vector2 center, float distance)
        {
            switch (gate)
            {
                case SpawnGate.North:
                    return center + new Vector2(0f, distance);
                case SpawnGate.East:
                    return center + new Vector2(distance, 0f);
                case SpawnGate.South:
                    return center + new Vector2(0f, -distance);
                case SpawnGate.West:
                    return center + new Vector2(-distance, 0f);
                default:
                    throw new ArgumentOutOfRangeException(nameof(gate), gate, null);
            }
        }
    }
}
