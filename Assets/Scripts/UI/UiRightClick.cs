using UnityEngine;
using UnityEngine.EventSystems;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A right-click on a control, which a uGUI <see cref="UnityEngine.UI.Button"/> ignores: it answers only the left
    /// button. Sits beside the button on the same object, so the left click still goes to the button and the right
    /// click comes here. The work grid uses it to step a priority back, as RimWorld's work tab does.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiRightClick : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>What a right-click does.</summary>
        public System.Action Clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right) Clicked?.Invoke();
        }

        /// <summary>Adds the handler to <paramref name="target"/>, or finds the one it has.</summary>
        public static UiRightClick On(GameObject target)
        {
            UiRightClick handler = target.GetComponent<UiRightClick>();
            return handler != null ? handler : target.AddComponent<UiRightClick>();
        }
    }
}
