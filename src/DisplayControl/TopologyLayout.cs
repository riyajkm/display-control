using System;
using System.Collections.Generic;

namespace DisplayControl
{
    // A desktop layout in the binary form Windows uses: one path per screen, pointing at mode records that hold
    // its resolution, position and refresh rate. Kept as raw bytes, so everything Windows told us goes back
    // unchanged. No Windows calls here, which keeps it testable without monitors.
    class TopologyLayout
    {
        public const int PathSize = 72, ModeSize = 64;            // DISPLAYCONFIG_PATH_INFO, DISPLAYCONFIG_MODE_INFO
        const int SourceMode = 12, TargetMode = 32;               // mode indexes inside a path
        const int PosX = 28, PosY = 32;                           // desktop position inside a source mode

        public readonly byte[] Paths, Modes;

        public TopologyLayout(byte[] paths, byte[] modes) { Paths = paths; Modes = modes; }

        public int Count { get { return Paths.Length / PathSize; } }
        public int ModeCount { get { return Modes.Length / ModeSize; } }

        // The same layout with some screens left out. Windows needs one screen at 0,0 (the main one), so if that
        // one goes, everything shifts to put the first remaining screen there.
        public TopologyLayout Without(ICollection<int> skip)
        {
            var paths = new List<byte>();
            var modes = new List<byte>();
            var moved = new Dictionary<int, int>();   // old mode index -> new; mirrored screens share a source mode
            var sources = new List<int>();
            for (int i = 0; i < Count; i++)
            {
                if (skip.Contains(i)) continue;
                var path = new byte[PathSize];
                Buffer.BlockCopy(Paths, i * PathSize, path, 0, PathSize);
                foreach (int field in new[] { SourceMode, TargetMode })
                {
                    int old = Get(path, field), now;
                    if (old < 0 || old >= ModeCount) continue;   // -1 = no mode recorded
                    if (!moved.TryGetValue(old, out now))
                    {
                        now = moved.Count;
                        moved[old] = now;
                        var mode = new byte[ModeSize];
                        Buffer.BlockCopy(Modes, old * ModeSize, mode, 0, ModeSize);
                        modes.AddRange(mode);
                        if (field == SourceMode) sources.Add(now);
                    }
                    Put(path, field, now);
                }
                paths.AddRange(path);
            }

            var m = modes.ToArray();
            bool hasMain = false;
            foreach (int s in sources) if (Get(m, s * ModeSize + PosX) == 0 && Get(m, s * ModeSize + PosY) == 0) hasMain = true;
            if (!hasMain && sources.Count > 0)
            {
                int dx = Get(m, sources[0] * ModeSize + PosX), dy = Get(m, sources[0] * ModeSize + PosY);
                foreach (int s in sources)
                {
                    Put(m, s * ModeSize + PosX, Get(m, s * ModeSize + PosX) - dx);
                    Put(m, s * ModeSize + PosY, Get(m, s * ModeSize + PosY) - dy);
                }
            }
            return new TopologyLayout(paths.ToArray(), m);
        }

        static int Get(byte[] b, int at) { return BitConverter.ToInt32(b, at); }
        static void Put(byte[] b, int at, int value) { Buffer.BlockCopy(BitConverter.GetBytes(value), 0, b, at, 4); }
    }
}
