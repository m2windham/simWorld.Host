using System.Collections.Generic;

namespace SimWorldHost
{
    /// <summary>One thing that went wrong on the host's side: when (game tick), where, and the exception's words.</summary>
    public readonly struct HostFault
    {
        public HostFault(int tick, string source, string message)
        {
            Tick = tick;
            Source = source ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public int Tick { get; }
        public string Source { get; }
        public string Message { get; }
    }

    /// <summary>
    /// What went wrong in the host since it started, beside the core's own <c>GodViewSnapshot.Faults</c>: a tick that
    /// threw out of the simulation (<see cref="SimHarness"/>). The error notice (<c>UI/FaultNotice.cs</c>) reads both.
    /// Kept to the last <see cref="Capacity"/>; <see cref="Count"/> keeps counting, so a reader can tell new ones from old.
    /// </summary>
    public static class HostFaults
    {
        public const int Capacity = 20;

        private static readonly List<HostFault> Recent = new List<HostFault>();

        /// <summary>How many have ever been added (not only the ones kept).</summary>
        public static int Count { get; private set; }

        /// <summary>The newest, or default when there is none.</summary>
        public static HostFault Latest => Recent.Count > 0 ? Recent[Recent.Count - 1] : default;

        public static IReadOnlyList<HostFault> All => Recent;

        public static void Add(int tick, string source, string message)
        {
            if (Recent.Count >= Capacity) Recent.RemoveAt(0);
            Recent.Add(new HostFault(tick, source, message));
            Count++;
        }

        /// <summary>Forgets them all (a test).</summary>
        public static void Clear()
        {
            Recent.Clear();
            Count = 0;
        }
    }
}
