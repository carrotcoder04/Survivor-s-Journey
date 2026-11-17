using Network.Photon;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// A live preview of a character class inside the UI: the class's "Visuals" (the same sprites and animator the
    /// match and the Home map use) are placed on a small stage far from the world, filmed by their own orthographic
    /// camera into a RenderTexture and shown by a RawImage. The camera only renders while the preview is visible.
    /// <see cref="Catalog"/> is set by Home (the player prefab catalog of the map).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterPreview : MonoBehaviour
    {
        private const int TextureSize = 256;
        private const float StageSpacing = 50f;
        private static readonly Vector3 StageOrigin = new Vector3(-10000f, -10000f, 0f);
        private static int _nextStage;

        /// <summary>Player prefabs by class; each has a "Visuals" child.</summary>
        public static PlayerPrefabCatalog Catalog { get; set; }

        private RawImage _image;
        private Camera _camera;
        private RenderTexture _texture;
        private Transform _stage;
        private GameObject _visuals;
        private int _shownClass = -1;

        /// <summary>A square preview filling <paramref name="host"/> (kept square), ignored by its layout.</summary>
        public static CharacterPreview Create(RectTransform host)
        {
            var go = new GameObject("CharacterPreview", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter),
                typeof(LayoutElement));
            var rect = (RectTransform)go.transform;
            rect.SetParent(host, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var fitter = go.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;
            var preview = go.AddComponent<CharacterPreview>();
            preview._image = go.GetComponent<RawImage>();
            preview._image.raycastTarget = false;
            preview._image.enabled = false;
            return preview;
        }

        /// <summary>Shows <paramref name="characterClass"/> (same class again: nothing to do).</summary>
        public void Show(byte characterClass)
        {
            if (_shownClass == characterClass && _visuals != null)
                return;

            Clear();
            var prefab = Catalog != null ? Catalog.Get(characterClass) : null;
            Transform source = prefab != null ? prefab.transform.Find("Visuals") : null;
            if (source == null)
                return;

            EnsureStage();
            _visuals = Instantiate(source.gameObject, _stage, false);
            _visuals.name = "PreviewVisuals";
            _visuals.transform.localPosition = Vector3.zero;
            _shownClass = characterClass;
            Frame();
            _image.texture = _texture;
            _image.enabled = true;
            _camera.enabled = isActiveAndEnabled;
        }

        public void Clear()
        {
            if (_visuals != null)
                Destroy(_visuals);
            _visuals = null;
            _shownClass = -1;
            if (_image != null)
                _image.enabled = false;
            if (_camera != null)
                _camera.enabled = false;
        }

        private void OnEnable()
        {
            if (_camera != null)
                _camera.enabled = _visuals != null;
        }

        private void OnDisable()
        {
            if (_camera != null)
                _camera.enabled = false;
        }

        private void OnDestroy()
        {
            if (_stage != null)
                Destroy(_stage.gameObject);
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
            }
        }

        private void EnsureStage()
        {
            if (_stage != null)
                return;

            _stage = new GameObject("CharacterPreviewStage").transform;
            _stage.position = StageOrigin + new Vector3(StageSpacing * _nextStage++, 0f, 0f);

            _texture = new RenderTexture(TextureSize, TextureSize, 16, RenderTextureFormat.ARGB32) { name = "CharacterPreview" };
            var cameraObject = new GameObject("PreviewCamera");
            cameraObject.transform.SetParent(_stage, false);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.targetTexture = _texture;
            _camera.nearClipPlane = 0.01f;
            _camera.farClipPlane = 50f;
            _camera.depth = -100f;
            _camera.enabled = false;
        }

        /// <summary>Centres the camera on the character's sprites with a little margin.</summary>
        private void Frame()
        {
            var renderers = _visuals.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = new Bounds(_stage.position + Vector3.up * 0.6f, Vector3.one * 1.2f);
            bool first = true;
            foreach (Renderer renderer in renderers)
            {
                if (!(renderer is SpriteRenderer) && !(renderer is MeshRenderer))
                    continue;

                if (first)
                {
                    bounds = renderer.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            _camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, _stage.position.z - 10f);
            _camera.orthographicSize = Mathf.Max(0.5f, Mathf.Max(bounds.extents.y, bounds.extents.x) * 1.2f);
        }
    }
}
