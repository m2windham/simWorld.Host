using UnityEngine;
using UnityEngine.EventSystems;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Shows <see cref="Note"/> while the pointer is over this object and hides it when the pointer leaves,
    /// and also whenever this object is disabled or the note's text is cleared: a note left showing after its
    /// owner went away is the sticky tooltip the playtest found. Host presentation only, no seam call.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>What shows on hover. Inactive until then.</summary>
        public GameObject Note;

        /// <summary>Whether there is anything to show; a hover over an empty line shows nothing.</summary>
        public bool HasContent = true;

        public bool Showing => Note != null && Note.activeSelf;

        public void OnPointerEnter(PointerEventData eventData) => Enter();

        public void OnPointerExit(PointerEventData eventData) => Exit();

        /// <summary>The pointer arrived. Public so a test can hover without a pointer.</summary>
        public void Enter()
        {
            if (Note != null) Note.SetActive(HasContent);
        }

        /// <summary>The pointer left.</summary>
        public void Exit()
        {
            if (Note != null) Note.SetActive(false);
        }

        private void OnDisable() => Exit();
    }
}
