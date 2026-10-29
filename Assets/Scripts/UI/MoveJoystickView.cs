using Gameplay.Combat;
using Network.Photon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Fixed on-screen movement joystick (bottom-left). Dragging from the base moves the knob and feeds the move
    /// direction to <see cref="FusionInputCollector.SetUiMove"/>; keyboard movement keeps working alongside.
    /// It only produces input: movement itself stays the networked PlayerMovement simulation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MoveJoystickView : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] private RectTransform knob;
        [SerializeField] private Image knobImage;
        [SerializeField] private Sprite knobIdle;
        [SerializeField] private Sprite knobHeld;
        [Tooltip("Knob travel in this RectTransform's local units; full strength at the edge.")]
        [SerializeField, Min(1f)] private float radius = 90f;
        [Tooltip("Fraction of the radius ignored around the center.")]
        [SerializeField, Range(0f, 0.5f)] private float deadZone = 0.12f;

        private int _pointerId = int.MinValue;

        public void Configure(RectTransform knobTransform, Image knobGraphic, Sprite idle, Sprite held, float travelRadius)
        {
            knob = knobTransform;
            knobImage = knobGraphic;
            knobIdle = idle;
            knobHeld = held;
            radius = travelRadius;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != int.MinValue)
                return;

            _pointerId = eventData.pointerId;
            if (knobImage != null && knobHeld != null)
                knobImage.sprite = knobHeld;
            UpdateDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId)
                UpdateDrag(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId)
                Release();
        }

        private void OnDisable()
        {
            Release();
        }

        private void UpdateDrag(PointerEventData eventData)
        {
            RectTransform area = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;

            Vector2 offset = local - area.rect.center;
            if (knob != null)
                knob.anchoredPosition = MoveJoystickRules.KnobOffset(offset, radius);
            FusionInputCollector.SetUiMove(MoveJoystickRules.ToMove(offset, radius, deadZone));
        }

        private void Release()
        {
            _pointerId = int.MinValue;
            if (knob != null)
                knob.anchoredPosition = Vector2.zero;
            if (knobImage != null && knobIdle != null)
                knobImage.sprite = knobIdle;
            FusionInputCollector.SetUiMove(Vector2.zero);
        }
    }
}
