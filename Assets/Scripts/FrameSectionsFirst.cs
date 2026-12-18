using UnityEngine;

namespace SimWorldHost
{
    /// <summary>Starts <see cref="FrameSections"/>' stopwatch before any other script's Update and LateUpdate.</summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class FrameSectionsFirst : MonoBehaviour
    {
        private void Update() => FrameSections.BeginUpdate();
        private void LateUpdate() => FrameSections.BeginLateUpdate();
    }
}
