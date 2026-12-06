using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GLTFast;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace CollisionCheck
{
    /// <summary>
    /// Debug helper: loads default probe and target glTF models at runtime,
    /// initializes the BVHs, and positions them close together for collision
    /// testing. Auto-discovers ProbeBvh / TargetBvh in the scene.
    /// </summary>
    public class DebugModelLoader : MonoBehaviour
    {
        [Header("Default model paths")]
        [SerializeField] private string _probePath = @"C:\Users\mdey1\Downloads\New folder\adjustable_spannerwrench.glb";
        [SerializeField] private string _targetPath = @"C:\Users\mdey1\Downloads\New folder\v8_engine.glb";

        [Header("Debug positioning (world space)")]
        [Tooltip("Where to place the probe (spanner) after loading.")]
        [SerializeField] private Vector3 _probePosition = new Vector3(0f, 0f, 0f);

        [Tooltip("Where to place the target (engine) after loading — start very close to the probe.")]
        [SerializeField] private Vector3 _targetPosition = new Vector3(0.15f, 0f, 0f);

        [Header("Behaviour")]
        [SerializeField] private bool _loadOnAwake = true;
        [SerializeField] private bool _loadOnStart = false;

        private ProbeBvh _probe;
        private TargetBvh _target;
        private Transform _probeRoot;
        private Transform _targetRoot;

        private async void Awake()
        {
            _probe = FindObjectOfType<ProbeBvh>();
            _target = FindObjectOfType<TargetBvh>();
            _probeRoot = _probe != null ? _probe.transform : null;
            _targetRoot = _target != null ? _target.transform : null;

            if (_loadOnAwake)
                await LoadBoth();
        }

        private async void Start()
        {
            if (!_loadOnAwake && _loadOnStart)
                await LoadBoth();
        }

        [ContextMenu("Load Debug Models")]
        public void LoadDebugModels() => _ = LoadBoth();

        private async Task LoadBoth()
        {
            if (_probe == null || _target == null)
            {
                Debug.LogError("[DebugModelLoader] Could not find ProbeBvh or TargetBvh in scene.");
                return;
            }

            Debug.Log($"[DebugModelLoader] Loading probe (spanner): {_probePath}");
            await LoadModel(_probePath, _probeRoot, _probe.Initialize);
            _probeRoot.position = _probePosition;

            Debug.Log($"[DebugModelLoader] Loading target (engine): {_targetPath}");
            await LoadModel(_targetPath, _targetRoot, _target.Initialize);
            _targetRoot.position = _targetPosition;

            Debug.Log("[DebugModelLoader] Both models loaded. Collision pipeline should now be active.");
        }

        private async Task LoadModel(string path, Transform root, Action<Mesh> onReady)
        {
            // Clear any previous import under this root
            for (int i = root.childCount - 1; i >= 0; i--)
                Destroy(root.GetChild(i).gameObject);

            var gltf = new GltfImport();
            bool loaded = await gltf.Load(new Uri(path).AbsoluteUri);
            if (!loaded)
            {
                Debug.LogError($"[DebugModelLoader] glTF load failed: {path}");
                return;
            }

            var instantiator = new GameObjectInstantiator(gltf, root);
            bool instantiated = await gltf.InstantiateMainSceneAsync(instantiator);
            if (!instantiated)
            {
                Debug.LogError($"[DebugModelLoader] glTF instantiation failed: {path}");
                return;
            }

            CombineIntoSingleMesh(root);
            onReady(root.GetComponent<MeshFilter>().sharedMesh);
        }

        private void CombineIntoSingleMesh(Transform root)
        {
            var filters = root.GetComponentsInChildren<MeshFilter>();
            if (filters.Length == 0)
            {
                Debug.LogWarning($"[DebugModelLoader] No MeshFilters found under '{root.name}' after import.");
                return;
            }

            var combines = new List<CombineInstance>(filters.Length);
            foreach (var filter in filters)
            {
                if (filter.sharedMesh == null) continue;
                combines.Add(new CombineInstance
                {
                    mesh = filter.sharedMesh,
                    transform = root.worldToLocalMatrix * filter.transform.localToWorldMatrix
                });
            }

            var combined = new Mesh { indexFormat = IndexFormat.UInt32 };
            combined.CombineMeshes(combines.ToArray(), mergeSubMeshes: true, useMatrices: true);
            combined.RecalculateBounds();

            var rootFilter = root.GetComponent<MeshFilter>();
            if (rootFilter == null) rootFilter = root.gameObject.AddComponent<MeshFilter>();
            rootFilter.sharedMesh = combined;

            var rootRenderer = root.GetComponent<MeshRenderer>();
            if (rootRenderer == null) rootRenderer = root.gameObject.AddComponent<MeshRenderer>();
            if (rootRenderer.sharedMaterial == null)
                rootRenderer.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));

            foreach (var filter in filters)
            {
                if (filter.transform == root) continue;
                Destroy(filter.gameObject);
            }
        }
    }
}
