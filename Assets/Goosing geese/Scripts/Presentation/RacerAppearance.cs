using System;
using System.Collections.Generic;
using GoosingGeese.Racing;
using UnityEngine;

namespace GoosingGeese.Presentation
{
    [DefaultExecutionOrder(500)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "", "Assembly-CSharp", "RacerAppearance")]
    public class RacerAppearance : MonoBehaviour
    {
        private const float RaceVisualScale = 2f;
        private const float CompactModelScale = 0.45f;

        [SerializeField, Min(0.1f)] private float _modelLength = 5f;
        [SerializeField] private GameObject _compactModel;
        [SerializeField] private Transform _visualRoot;
        private Renderer[] _originalRenderers;
        private GameObject _replacement;
        private OverheatTracker _overheat;
        private RacerOverheatView _explosionView;
        [SerializeField, HideInInspector] private List<Material> _ownedMaterials = new List<Material>();

        public event Action AppearanceChanged;

        private void Awake()
        {
            var originals = new List<Renderer>();

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer || renderer.name == "Sweat")
                    continue;

                originals.Add(renderer);
            }

            _originalRenderers = originals.ToArray();
            _overheat = GetComponent<OverheatTracker>();
            _explosionView = GetComponentInChildren<RacerOverheatView>(true);
        }

        private void LateUpdate()
        {
            bool visible = (_overheat == null || _overheat.IsExploded == false) && (_explosionView == null || _explosionView.HasExploded == false);
            SetOriginalVisibility(_replacement == null && visible);

            if (_replacement != null)
                _replacement.SetActive(visible);
        }

        private void OnDestroy()
        {
            foreach (Material material in _ownedMaterials)
            {
                if (material != null)
                    Destroy(material);
            }

            _ownedMaterials.Clear();
        }

        public void ShowOriginal(Color tint)
        {
            ClearReplacement();
            SetOriginalVisibility(true);

            foreach (Renderer renderer in _originalRenderers)
            {
                Material material = renderer.material;

                if (_ownedMaterials.Contains(material) == false)
                    _ownedMaterials.Add(material);

                material.color = tint;
            }

            AppearanceChanged?.Invoke();
        }

        public void ShowModel(GameObject prefab)
        {
            if (prefab == null)
                return;

            ClearReplacement();
            SetOriginalVisibility(false);
            Transform visualRoot = _visualRoot != null ? _visualRoot : transform;
            Vector3 offset = transform.InverseTransformPoint(visualRoot.position);
            offset.y = 0f;
            _replacement = Instantiate(prefab, visualRoot, false);
            _replacement.name = "Selected model";
            _replacement.transform.SetPositionAndRotation(transform.TransformPoint(offset), transform.rotation);
            float boundsPivotHeight = _replacement.transform.position.y;
            Bounds bounds = new Bounds(_replacement.transform.position, Vector3.zero);
            float lowestPoint = float.PositiveInfinity;

            foreach (Renderer renderer in _replacement.GetComponentsInChildren<Renderer>())
            {
                Bounds rendererBounds = renderer.bounds;
                bounds.Encapsulate(rendererBounds);
                lowestPoint = Mathf.Min(lowestPoint, rendererBounds.min.y);
            }

            float length = Mathf.Max(bounds.size.x, bounds.size.z);

            if (length > Mathf.Epsilon)
            {
                float normalizedScale = _modelLength / length;
                float visualScale = RaceVisualScale * (prefab == _compactModel ? CompactModelScale : 1f);
                _replacement.transform.localScale *= normalizedScale * visualScale;

                if (visualScale != 1f)
                {
                    float floorOffset = lowestPoint - boundsPivotHeight;
                    _replacement.transform.position += Vector3.up * (floorOffset * normalizedScale * (1f - visualScale));
                }
            }

            foreach (Collider collider in _replacement.GetComponentsInChildren<Collider>())
                collider.enabled = false;

            AppearanceChanged?.Invoke();
        }

        private void ClearReplacement()
        {
            if (_replacement == null)
                return;

            _replacement.SetActive(false);
            Destroy(_replacement);
            _replacement = null;
        }

        private void SetOriginalVisibility(bool visible)
        {
            foreach (Renderer renderer in _originalRenderers)
            {
                if (renderer != null)
                    renderer.enabled = visible;
            }
        }
    }
}
