using UnityEngine;

namespace SimWorldHost
{
    /// <summary>Reads <see cref="FrameSections"/>' stopwatch after every other script's Update and LateUpdate.</summary>
    [DefaultExecutionOrder(32000)]
    public sealed class FrameSectionsLast : MonoBehaviour
    {
        private void Update() => FrameSections.EndUpdate();
        private void LateUpdate() => FrameSections.EndLateUpdate();
    }
}
