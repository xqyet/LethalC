using BepInEx;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;

namespace LethalESP
{
    [BepInPlugin(pluginGuid, pluginName, pluginVersion)]
    public class LethalESP : BaseUnityPlugin
    {
        // Basic plugin information
        public const string pluginGuid = "lethalesp.lethalcompany.mod";
        public const string pluginName = "LethalESP";
        public const string pluginVersion = "9.1.1.0";

        // Singleton instance
        public static LethalESP Instance;

        // Lists to track objects in each round of the game
        public List<GrabbableObject> GrabbableObjects = new List<GrabbableObject>();
        public List<Turret> Turrets = new List<Turret>();
        public List<Landmine> Landmines = new List<Landmine>();

        // ESP toggles
        private bool EnableEnemyAIESP { get; set; } = true;
        private bool EnableMapHazardsESP { get; set; } = true;
        private bool EnableGrabbableObjectsESP { get; set; } = true;

        private List<Vector3> breadcrumbPoints = new List<Vector3>();
        private LineRenderer breadcrumbLine;
        private GameObject breadcrumbLineObj;
        private float breadcrumbTimer = 0f;
        private float breadcrumbInterval = 0.15f;
        private float breadcrumbMinDistance = 0.5f;

        private bool EnableBreadcrumbs { get; set; } = true;

        private GameObject testCameraCube;

        private List<GameObject> breadcrumbMarkers = new List<GameObject>();

        public void Awake()
        {
            if (Instance != null)
            {
                Logger.LogError($"Another instance of {pluginName} is already loaded");
                Destroy(this);
                return;
            }
            Instance = this;
            Logger.LogInfo($"{pluginName} {pluginVersion} loaded");

            try
            {
                breadcrumbLineObj = new GameObject("BreadcrumbLine");
                breadcrumbLine = breadcrumbLineObj.AddComponent<LineRenderer>();

                breadcrumbLine.useWorldSpace = true;
                breadcrumbLine.positionCount = 0;
                breadcrumbLine.widthMultiplier = 0.35f;
                breadcrumbLine.numCapVertices = 8;
                breadcrumbLine.numCornerVertices = 8;
                breadcrumbLine.alignment = LineAlignment.View;

                // Important: use an unlit shader
                Shader shader = Shader.Find("Unlit/Color");
                if (shader == null) shader = Shader.Find("Sprites/Default");

                breadcrumbLine.material = new Material(shader);
                breadcrumbLine.material.color = Color.magenta;

                breadcrumbLine.startColor = Color.magenta;
                breadcrumbLine.endColor = Color.magenta;

                breadcrumbLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                breadcrumbLine.receiveShadows = false;

                UnityEngine.Object.DontDestroyOnLoad(breadcrumbLineObj);
                Logger.LogInfo("[Breadcrumb] 3D LineRenderer created");
            }
            catch (Exception e)
            {
                Debug.LogError("[LethalESP] Failed to create Breadcrumb: " + e);
            }

            // Enable hooks for tracking game object spawning
            Harmony harmony = new Harmony(Guid.NewGuid().ToString());
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            
        }

        public void OnGUI()
        {
            // remove the destroyed objects
            GrabbableObjects = GrabbableObjects.Where(obj => obj != null).ToList();
            Turrets = Turrets.Where(obj => obj != null).ToList();
            Landmines = Landmines.Where(obj => obj != null).ToList();

            if (EnableEnemyAIESP)
            {
                Render.DrawString(new Vector2(5, 2), "EnemyAI ESP Enabled", Color.red, false);
                DrawEnemyAIESP();
            }

            if (EnableMapHazardsESP)
            {
                Render.DrawString(new Vector2(5, 20), "MapHazards ESP Enabled", Color.yellow, false);
                DrawMapHazardsESP();
            }

            if (EnableGrabbableObjectsESP)
            {
                Render.DrawString(new Vector2(5, 40), "GrabbableObjects ESP Enabled", Color.green, false);
                DrawGrabbableObjectsESP();
            }

            DrawBreadcrumbs();
        }

        public void UpdateESP()
        {
            Logger.LogInfo("Update is running");

            if (Keyboard.current.f10Key.wasPressedThisFrame)
            {
                EnableEnemyAIESP = !EnableEnemyAIESP;
            }

            if (Keyboard.current.f11Key.wasPressedThisFrame)
            {
                EnableMapHazardsESP = !EnableMapHazardsESP;
            }

            if (Keyboard.current.f12Key.wasPressedThisFrame)
            {
                EnableGrabbableObjectsESP = !EnableGrabbableObjectsESP;
            }
            if (Keyboard.current.f8Key.wasPressedThisFrame)
            {
                SpawnGoldBarInShip();
            }
            if (Keyboard.current.f7Key.wasPressedThisFrame)
            {
                SpawnItem("shotgun");
            }

            if (Keyboard.current.f6Key.wasPressedThisFrame)
            {
                SpawnItem("jetpack");
            }
            if (Keyboard.current.f4Key.wasPressedThisFrame)
            {
                GiveShotgunAmmo();
            }
            if (Keyboard.current.f9Key.wasPressedThisFrame)
            {
                EnableBreadcrumbs = !EnableBreadcrumbs;

                foreach (GameObject marker in breadcrumbMarkers)
                {
                    if (marker != null)
                        marker.SetActive(EnableBreadcrumbs);
                }
            }
            if (EnableBreadcrumbs)
            {
                UpdateBreadcrumbs();
            }

        }

        private void GiveShotgunAmmo()
        {
            var player = GameNetworkManager.Instance?.localPlayerController;
            if (player == null) return;

            // Look for a shotgun in inventory
            foreach (var item in player.ItemSlots)
            {
                if (item == null) continue;

                if (item.name.ToLower().Contains("shotgun"))
                {
                    var shotgun = item as ShotgunItem;

                    if (shotgun != null)
                    {
                        shotgun.shellsLoaded = 2; // full reload
                        shotgun.safetyOn = false;

                        Logger.LogInfo("[Ammo] Shotgun reloaded");
                        return;
                    }
                }
            }

            Logger.LogWarning("[Ammo] No shotgun found in inventory");
        }

        private void SpawnGoldBarInShip()
        {
            if (GameNetworkManager.Instance == null) return;

            var player = GameNetworkManager.Instance.localPlayerController;
            if (player == null) return;

            GrabbableObject goldBarPrefab = Resources.FindObjectsOfTypeAll<GrabbableObject>()
                .FirstOrDefault(g => g.name.ToLower().Contains("goldbar"));

            if (goldBarPrefab == null)
            {
                Logger.LogWarning("[GoldBar] Could not find GoldBar prefab.");
                return;
            }

            Vector3 spawnPos = player.transform.position + player.transform.forward * 2f + Vector3.up * 0.5f;

            GameObject goldBar = Instantiate(goldBarPrefab.gameObject, spawnPos, Quaternion.identity);
            goldBar.name = "SpawnedGoldBar";

            // ✅ Make it behave like a real item
            var grabbable = goldBar.GetComponent<GrabbableObject>();
            if (grabbable != null)
            {
                grabbable.fallTime = 0f;
                grabbable.hasHitGround = true;
                grabbable.isInShipRoom = true;
                grabbable.isInElevator = true;
            }

            // ✅ Try to network spawn it (HOST ONLY)
            var netObj = goldBar.GetComponent<NetworkObject>();
            if (netObj != null && NetworkManager.Singleton.IsHost)
            {
                netObj.Spawn();
                Logger.LogInfo("[GoldBar] Network spawned.");
            }
            else
            {
                Logger.LogWarning("[GoldBar] Not host or missing NetworkObject; spawned local only.");
            }
        }

        private void SpawnItem(string itemName)
        {
            if (GameNetworkManager.Instance == null) return;

            var player = GameNetworkManager.Instance.localPlayerController;
            if (player == null) return;

            GrabbableObject prefab = Resources.FindObjectsOfTypeAll<GrabbableObject>()
                .FirstOrDefault(g => g.name.ToLower().Contains(itemName.ToLower()));

            if (prefab == null)
            {
                Logger.LogWarning($"[SpawnItem] Could not find: {itemName}");
                return;
            }

            Vector3 spawnPos = player.transform.position + player.transform.forward * 2f + Vector3.up * 0.5f;

            GameObject obj = Instantiate(prefab.gameObject, spawnPos, Quaternion.identity);
            obj.name = $"Spawned_{itemName}";

            // Make it behave properly
            var grabbable = obj.GetComponent<GrabbableObject>();
            if (grabbable != null)
            {
                grabbable.fallTime = 0f;
                grabbable.hasHitGround = true;
                grabbable.isInShipRoom = true;
                grabbable.isInElevator = true;
            }

            // Network spawn (host only)
            var netObj = obj.GetComponent<NetworkObject>();
            if (netObj != null && NetworkManager.Singleton.IsHost)
            {
                netObj.Spawn();
                Logger.LogInfo($"[SpawnItem] Spawned {itemName} (networked)");
            }
            else
            {
                Logger.LogWarning($"[SpawnItem] Spawned {itemName} locally only");
            }
        }

        private void CreateCameraTestCube()
        {
            if (testCameraCube != null) return;
            if (GameNetworkManager.Instance == null) return;

            var player = GameNetworkManager.Instance.localPlayerController;
            if (player == null || player.gameplayCamera == null) return;

            testCameraCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            testCameraCube.name = "CameraTestCube";

            testCameraCube.transform.SetParent(player.gameplayCamera.transform);
            testCameraCube.transform.localPosition = new Vector3(0f, 0f, 3f);
            testCameraCube.transform.localRotation = Quaternion.identity;
            testCameraCube.transform.localScale = Vector3.one * 0.5f;

            testCameraCube.layer = player.gameplayCamera.gameObject.layer;

            Renderer r = testCameraCube.GetComponent<Renderer>();
            Shader shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");

            r.material = new Material(shader);
            r.material.color = Color.magenta;

            Collider c = testCameraCube.GetComponent<Collider>();
            if (c != null) Destroy(c);

            Logger.LogInfo("[Breadcrumb Test] Camera test cube created");
        }

        private void DrawEnemyAIESP()
        {
            if (RoundManager.Instance == null || GameNetworkManager.Instance.localPlayerController == null || GameNetworkManager.Instance.localPlayerController.gameplayCamera == null)
            {
                return;
            }

            foreach (EnemyAI enemy in RoundManager.Instance.SpawnedEnemies)
            {
                (Vector3 componentTopPos, Vector3 componentBottomPos) = GetComponentTopBottom(enemy, false, 2f);

                Vector3 worldToScreenComponentTopPos = GameNetworkManager.Instance.localPlayerController.gameplayCamera.WorldToScreenPoint(componentTopPos);
                Vector3 worldToScreenComponentBottomPos = GameNetworkManager.Instance.localPlayerController.gameplayCamera.WorldToScreenPoint(componentBottomPos);

                if (worldToScreenComponentTopPos.z > 0f && worldToScreenComponentBottomPos.z > 0f)
                {
                    DrawBoxESP(worldToScreenComponentBottomPos, worldToScreenComponentTopPos, Color.red, 1f, true, enemy.name);
                }
            }
        }

        private void UpdateBreadcrumbs()
        {
            if (GameNetworkManager.Instance == null) return;

            var player = GameNetworkManager.Instance.localPlayerController;
            if (player == null) return;

            breadcrumbTimer += Time.deltaTime;

            if (breadcrumbTimer >= breadcrumbInterval)
            {
                breadcrumbTimer = 0f;

                Vector3 pos = player.transform.position;

                if (Physics.Raycast(pos, Vector3.down, out RaycastHit hit, 5f))
                {
                    pos = hit.point + Vector3.up * 0.05f;
                }

                if (breadcrumbPoints.Count == 0 ||
                    Vector3.Distance(breadcrumbPoints[breadcrumbPoints.Count - 1], pos) >= breadcrumbMinDistance)
                {
                    breadcrumbPoints.Add(pos);

                    GrabbableObject sample = FindObjectsOfType<GrabbableObject>()
    .FirstOrDefault(g => g.name.ToLower().Contains("key"));
                    Logger.LogInfo($"Grabbable count: {GrabbableObjects.Count}");

                    if (sample != null)
                    {
                        GameObject marker = Instantiate(sample.gameObject);
                        foreach (Renderer r in marker.GetComponentsInChildren<Renderer>())
                        {
                            Material mat = new Material(r.material);
                            mat.color = Color.magenta;

                            mat.EnableKeyword("_EMISSION");
                            mat.SetColor("_EmissionColor", Color.magenta * 2f);
                            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

                            r.material = mat;
                        }
                        marker.name = "BreadcrumbMarker";

                        // Position
                        marker.transform.position = pos;
                        marker.transform.localScale = Vector3.one * 0.15f;

                        Light glow = marker.AddComponent<Light>();
                        glow.type = LightType.Point;
                        glow.color = Color.magenta;
                        glow.intensity = .2f;
                        glow.range = 1f;
                        glow.shadows = LightShadows.None;

                        // Remove all logic + physics
                        foreach (var mb in marker.GetComponentsInChildren<MonoBehaviour>())
                            Destroy(mb);

                        foreach (var col in marker.GetComponentsInChildren<Collider>())
                            Destroy(col);

                        foreach (var rb in marker.GetComponentsInChildren<Rigidbody>())
                            Destroy(rb);

                        breadcrumbMarkers.Add(marker);
                    }
                }
            }

            if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
            {
                breadcrumbPoints.Clear();

                foreach (GameObject marker in breadcrumbMarkers)
                {
                    if (marker != null) Destroy(marker);
                }

                breadcrumbMarkers.Clear();

                if (breadcrumbLine != null)
                    breadcrumbLine.positionCount = 0;
            }
        }

        private void DrawMapHazardsESP()
        {
            if (GameNetworkManager.Instance.localPlayerController == null || GameNetworkManager.Instance.localPlayerController.gameplayCamera == null)
            {
                return;
            }

            // Combine all the components into a single IEnumerable
            IEnumerable<Component> components = Turrets.Cast<Component>()
                                                       .Concat(Landmines.Cast<Component>());

            // Return if there are no components to draw
            if (components == null || components.Count() == 0)
            {
                return;
            }

            foreach (Component component in components)
            {
                (Vector3 componentTopPos, Vector3 componentBottomPos) = GetComponentTopBottom(component, true, 1f);

                Vector3 worldToScreenComponentTopPos = GameNetworkManager.Instance.localPlayerController.gameplayCamera.WorldToScreenPoint(componentTopPos);
                Vector3 worldToScreenComponentBottomPos = GameNetworkManager.Instance.localPlayerController.gameplayCamera.WorldToScreenPoint(componentBottomPos);

                if (worldToScreenComponentTopPos.z > 0f && worldToScreenComponentBottomPos.z > 0f)
                {
                    DrawBoxESP(worldToScreenComponentBottomPos, worldToScreenComponentTopPos, Color.yellow, 1f, false, component.name);
                }
            }
        }

        public void DrawGrabbableObjectsESP()
        {
            if (GameNetworkManager.Instance.localPlayerController == null || GameNetworkManager.Instance.localPlayerController.gameplayCamera == null)
            {
                return;
            }

            foreach (GrabbableObject grabbableObject in GrabbableObjects)
            {
                if (grabbableObject.isHeld)
                {
                    continue;
                }

                (Vector3 componentTopPos, Vector3 componentBottomPos) = GetComponentTopBottom(grabbableObject, true, 1f);

                Vector3 worldToScreenComponentTopPos = GameNetworkManager.Instance.localPlayerController.gameplayCamera.WorldToScreenPoint(componentTopPos);
                Vector3 worldToScreenComponentBottomPos = GameNetworkManager.Instance.localPlayerController.gameplayCamera.WorldToScreenPoint(componentBottomPos);

                if (worldToScreenComponentTopPos.z > 0f && worldToScreenComponentBottomPos.z > 0f)
                {
                    DrawBoxESP(worldToScreenComponentBottomPos, worldToScreenComponentTopPos, Color.green, 1f, false, grabbableObject.name);
                }
            }
        }

        private (Vector3, Vector3) GetComponentTopBottom(Component component, bool pivotPoint, float size)
        {
            Vector3 componentPos = component.transform.position;

            Vector3 componentTopPos;
            Vector3 componentBottomPos;

            componentTopPos.x = componentPos.x;
            componentTopPos.z = componentPos.z;
            componentBottomPos.x = componentPos.x;
            componentBottomPos.z = componentPos.z;

            Collider[] renderers = component.GetComponentsInChildren<Collider>();
            foreach (Collider renderer in renderers)
            {
                size = Math.Max(Math.Max(Math.Max(renderer.bounds.max.y - renderer.bounds.min.y, renderer.bounds.max.x - renderer.bounds.min.x), renderer.bounds.max.z - renderer.bounds.min.z), size);
            }

            if (renderers.Length == 0)
            {
                Logger.LogWarning($"{component.name} HAS NO RENDERER");
            }

            if (pivotPoint)
            {
                componentTopPos.y = componentPos.y + (size / 2);
                componentBottomPos.y = componentPos.y - (size / 2);
            }
            else
            {
                componentTopPos.y = componentPos.y + size;
                componentBottomPos.y = componentPos.y;
            }

            return (componentTopPos, componentBottomPos);
        }

        private void DrawBreadcrumbs()
        {
            Render.DrawString(
                new Vector2(5, 60),
                $"Breadcrumbs {(EnableBreadcrumbs ? "Enabled" : "Disabled")} | Points: {breadcrumbPoints.Count}",
                Color.magenta,
                false
            );
        }

        private void DrawBoxESP(Vector3 bottomPos, Vector3 topPos, Color color, float widthOffset, bool snapLine, string label)
        {
            // Scale the pixel's position on screen
            bottomPos = ScaleVector(bottomPos);
            topPos = ScaleVector(topPos);

            // Check if the object is within the screen
            if (bottomPos.x < 0 || bottomPos.x > Screen.width || bottomPos.y < 0 || bottomPos.y > Screen.height)
            {
                return;
            }

            // Flip the y-coordinates after scaling
            topPos.y = Screen.height - topPos.y;
            bottomPos.y = Screen.height - bottomPos.y;

            // Calculate the width of the box
            float height = topPos.y - bottomPos.y;
            float width = height / widthOffset;

            // Draw the ESP box
            Render.DrawBox(bottomPos.x - (width / 2), bottomPos.y, width, height, color, 2f, label);

            // Snapline
            if (snapLine)
            {
                Render.DrawLine(new Vector2(Screen.width / 2, Screen.height / 2), new Vector2(bottomPos.x, bottomPos.y), color, 2f);
            }
        }

        // Scale the pixel's position on screen according to resolution vs default resolution (860x540)
        public static Vector3 ScaleVector(Vector3 position)
        {
            return new Vector3(
                position.x / GameNetworkManager.Instance.localPlayerController.gameplayCamera.pixelWidth * Screen.width,
                position.y / GameNetworkManager.Instance.localPlayerController.gameplayCamera.pixelHeight * Screen.height,
                position.z
            );
        }
    }
}
