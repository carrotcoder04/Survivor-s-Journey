using System;
using System.Collections.Generic;
using System.Linq;
using AnimViewer.Rules;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace AnimViewer
{
    /// <summary>
    /// Shows one avatar prefab with all game scripts stripped and plays any of its Animator's clips
    /// directly through a PlayableGraph, so state machine names and transitions don't matter.
    /// </summary>
    public sealed class AnimViewerStage : MonoBehaviour
    {
        private readonly List<AnimationClip> _clips = new List<AnimationClip>();

        private GameObject _holder;
        private GameObject _instance;
        private Animator _animator;
        private PlayableGraph _graph;
        private AnimationClipPlayable _clipPlayable;
        private float _time;

        public IReadOnlyList<AnimationClip> Clips => _clips;
        public int CurrentClip { get; private set; } = -1;
        public bool Loop { get; set; } = true;
        public float Speed { get; set; } = 1f;
        public Bounds ContentBounds { get; private set; } = new Bounds(Vector3.zero, Vector3.one);

        public event Action ContentChanged;
        public event Action ClipChanged;

        public bool Show(string resourcePath)
        {
            Clear();

            var prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab == null)
            {
                Debug.LogWarning($"[AnimViewer] Missing prefab at Resources/{resourcePath}");
                ContentChanged?.Invoke();
                return false;
            }

            // Instantiate under an inactive holder so no game script ever runs Awake, then strip them.
            _holder = new GameObject("Holder");
            _holder.SetActive(false);
            _holder.transform.SetParent(transform, false);
            _instance = Instantiate(prefab, _holder.transform);
            _instance.transform.localPosition = Vector3.zero; // some avatar prefabs are saved off-origin
            StripGameplay(_instance);
            _holder.SetActive(true);

            _animator = _instance.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
            if (_animator != null)
            {
                AnimationClip[] all = _animator.runtimeAnimatorController.animationClips;
                foreach (string clipName in AnimViewerRules.DistinctClipNames(all.Where(c => c != null).Select(c => c.name)))
                    _clips.Add(all.First(c => c != null && c.name == clipName));

                // The prefab's own controller would keep evaluating its default state (Idle) after our graph
                // and overwrite every pose; with it removed, the viewer graph is the only thing driving the Animator.
                _animator.runtimeAnimatorController = null;
            }

            if (_clips.Count > 0)
                PlayClip(0);

            ContentBounds = ComputeBounds();
            ContentChanged?.Invoke();
            return true;
        }

        public void PlayClip(int index)
        {
            if (index < 0 || index >= _clips.Count || _animator == null)
                return;

            DestroyGraph();
            _graph = PlayableGraph.Create("AnimViewer");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _clipPlayable = AnimationClipPlayable.Create(_graph, _clips[index]);
            AnimationPlayableOutput.Create(_graph, "viewer", _animator).SetSourcePlayable(_clipPlayable);

            CurrentClip = index;
            _time = 0f;
            Evaluate();
            ClipChanged?.Invoke();
        }

        private void Update()
        {
            if (!_graph.IsValid() || CurrentClip < 0)
                return;

            _time = AnimViewerRules.AdvanceTime(_time, Time.deltaTime * Speed, _clips[CurrentClip].length, Loop);
            Evaluate();
        }

        private void Evaluate()
        {
            _clipPlayable.SetTime(AnimViewerRules.ClipTime(_time, _clips[CurrentClip].length, Loop));
            _graph.Evaluate();
        }

        private static void StripGameplay(GameObject root)
        {
            // Several passes: a component another one [RequireComponent]s can only go after its dependent.
            for (int pass = 0; pass < 4; pass++)
            {
                MonoBehaviour[] scripts = root.GetComponentsInChildren<MonoBehaviour>(true);
                if (scripts.Length == 0)
                    break;
                for (int i = scripts.Length - 1; i >= 0; i--)
                {
                    if (scripts[i] != null && CanDestroy(scripts[i]))
                        DestroyImmediate(scripts[i]);
                }
            }

            foreach (Rigidbody2D body in root.GetComponentsInChildren<Rigidbody2D>(true))
                body.simulated = false;
            foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true))
                body.isKinematic = true;
        }

        private static bool CanDestroy(Component component)
        {
            Type type = component.GetType();
            foreach (Component other in component.GetComponents<Component>())
            {
                if (other == null || other == component)
                    continue;
                foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if (Requires(require.m_Type0, type) || Requires(require.m_Type1, type) || Requires(require.m_Type2, type))
                        return false;
                }
            }

            return true;
        }

        private static bool Requires(Type required, Type candidate) => required != null && required.IsAssignableFrom(candidate);

        private Bounds ComputeBounds()
        {
            Renderer[] renderers = _instance != null ? _instance.GetComponentsInChildren<Renderer>() : Array.Empty<Renderer>();
            if (renderers.Length == 0)
                return new Bounds(transform.position, Vector3.one);

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private void Clear()
        {
            DestroyGraph();
            _clips.Clear();
            CurrentClip = -1;
            _animator = null;
            if (_holder != null)
            {
                Destroy(_holder);
                _holder = null;
                _instance = null;
                Resources.UnloadUnusedAssets();
            }
        }

        private void DestroyGraph()
        {
            if (_graph.IsValid())
                _graph.Destroy();
        }

        private void OnDestroy() => DestroyGraph();
    }
}
