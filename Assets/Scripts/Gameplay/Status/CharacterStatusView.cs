using System.Collections.Generic;
using Gameplay.Combat;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Client: shows each active status effect's VFX (from the catalog) on the character and hides it when the
    /// effect ends. Instances are created once per type and reused. Disabled on the dedicated server.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterStatusView : MonoBehaviour
    {
        [SerializeField] private StatusEffectVisualCatalog catalog;
        [SerializeField] private CharacterStatus status;

        private readonly Dictionary<StatusEffectType, GameObject> _instances = new Dictionary<StatusEffectType, GameObject>();
        private static readonly StatusEffectType[] Types = (StatusEffectType[])System.Enum.GetValues(typeof(StatusEffectType));

        private void Awake()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            if (status == null)
                status = GetComponentInParent<CharacterStatus>() ?? GetComponentInChildren<CharacterStatus>(true);
        }

        private void OnEnable()
        {
            if (status != null)
                status.Changed += Refresh;
        }

        private void OnDisable()
        {
            if (status != null)
                status.Changed -= Refresh;
            HideAll();
        }

        // Effects also end by time without a state change on this peer, so the view re-checks every frame.
        private void LateUpdate()
        {
            Refresh();
        }

        private void Refresh()
        {
            if (catalog == null || status == null || !status.IsReady)
                return;

            foreach (StatusEffectType type in Types)
            {
                if (type == StatusEffectType.None)
                    continue;

                bool active = status.Has(type);
                if (_instances.TryGetValue(type, out GameObject instance))
                {
                    if (instance != null && instance.activeSelf != active)
                        instance.SetActive(active);
                    continue;
                }

                if (active && catalog.TryGet(type, out StatusEffectVisualCatalog.Entry entry))
                {
                    instance = Instantiate(entry.prefab, transform);
                    instance.name = $"Status_{type}";
                    instance.transform.localPosition = entry.localPosition;
                    _instances[type] = instance;
                }
            }
        }

        private void HideAll()
        {
            foreach (GameObject instance in _instances.Values)
            {
                if (instance != null)
                    instance.SetActive(false);
            }
        }
    }
}
