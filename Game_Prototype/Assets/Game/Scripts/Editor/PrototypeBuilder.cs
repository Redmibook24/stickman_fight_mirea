using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StickmanGame.Editor
{
    /// <summary>
    /// Собирает прототип из кода: префабы, сцену, пост-обработку и Windows-билд.
    /// Сцена генерируется, поэтому результат одинаков на любой машине и не ломается при слиянии.
    ///   Меню: Stickman → Собрать сцену / Собрать Windows-билд
    ///   Консоль: Unity.exe -batchmode -quit -projectPath . -executeMethod StickmanGame.Editor.PrototypeBuilder.BuildAll
    /// </summary>
    public static class PrototypeBuilder
    {
        const string Root = "Assets/Game";
        const string ScenePath = Root + "/Scenes/Game.unity";
        const string BuildPath = "Builds/Windows/StickmanFight.exe";

        [MenuItem("Stickman/Собрать сцену")]
        public static void BuildScene()
        {
            Directory.CreateDirectory(Root + "/Prefabs");
            Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(Root + "/Settings");
            AssetDatabase.Refresh();

            const string matPath = Root + "/Resources/SpriteUnlit.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(matPath) == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                AssetDatabase.CreateAsset(new Material(shader), matPath);
            }

            var enemy = SavePrefab(MakeFighter("Enemy", Team.Enemies, "enemy", NetworkTransform.AuthorityModes.Server, typeof(EnemyBrain)));
            var player = SavePrefab(MakeFighter("Player", Team.Players, "player", NetworkTransform.AuthorityModes.Owner, typeof(PlayerBrain)));

            var pickupGo = new GameObject("Pickup");
            pickupGo.AddComponent<NetworkObject>();
            ConfigureTransform(pickupGo.AddComponent<NetworkTransform>(), NetworkTransform.AuthorityModes.Server);
            pickupGo.AddComponent<Pickup>();
            var pickup = SavePrefab(pickupGo);

            var barrelGo = new GameObject("Barrel");
            barrelGo.AddComponent<NetworkObject>();
            barrelGo.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            barrelGo.AddComponent<BoxCollider2D>().size = new Vector2(0.75f, 0.75f);
            barrelGo.AddComponent<Barrel>();
            var barrel = SavePrefab(barrelGo);

            var crateGo = new GameObject("Crate");
            crateGo.AddComponent<NetworkObject>();
            crateGo.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            crateGo.AddComponent<BoxCollider2D>().size = new Vector2(0.9f, 0.9f);
            crateGo.AddComponent<Crate>();
            var crate = SavePrefab(crateGo);

            var matchGo = new GameObject("Match");
            matchGo.AddComponent<NetworkObject>();
            var director = matchGo.AddComponent<MatchDirector>();
            director.EnemyPrefab = enemy;
            director.PickupPrefab = pickup;
            director.BarrelPrefab = barrel;
            director.CratePrefab = crate;
            matchGo.AddComponent<BulletSystem>();
            var match = SavePrefab(matchGo);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.allowHDR = true; // нужен для bloom по ярким пулям и вспышкам
            cam.allowMSAA = false;
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.None;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<GameCamera>();

            var volumeGo = new GameObject("PostFx");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = MakePostProfile();

            var app = new GameObject("App");
            var net = app.AddComponent<NetworkManager>();
            var transport = app.AddComponent<UnityTransport>();
            net.NetworkConfig.NetworkTransport = transport;
            net.NetworkConfig.PlayerPrefab = player;
            var game = app.AddComponent<GameApp>();
            game.MatchPrefab = match;
            game.EnemyPrefab = enemy;
            game.PickupPrefab = pickup;
            game.BarrelPrefab = barrel;
            game.CratePrefab = crate;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.productName = "StickmanFight";
            // Как обычная игра: на весь экран в разрешении рабочего стола (настраивается в меню).
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log($"[Stickman] сцена собрана: {ScenePath}");
        }

        [MenuItem("Stickman/Собрать Windows-билд")]
        public static void BuildWindows()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = BuildPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            Debug.Log($"[Stickman] билд: {report.summary.result}, {report.summary.totalSize / (1024 * 1024)} МБ, ошибок {report.summary.totalErrors}");
            if (report.summary.result != BuildResult.Succeeded && Application.isBatchMode)
                EditorApplication.Exit(1);
        }

        public static void BuildAll()
        {
            BuildScene();
            BuildWindows();
        }

        static GameObject MakeFighter(string name, Team team, string skin, NetworkTransform.AuthorityModes mode, System.Type brain)
        {
            var go = new GameObject(name);
            go.AddComponent<NetworkObject>();
            ConfigureTransform(go.AddComponent<NetworkTransform>(), mode);
            var body = go.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.freezeRotation = true;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            go.AddComponent<CircleCollider2D>().radius = 0.38f;
            var fighter = go.AddComponent<Fighter>();
            fighter.Team = team;
            fighter.Skin = skin;
            fighter.MaxHp = 100;
            go.AddComponent(brain);
            return go;
        }

        /// <summary>Вид сверху: синхронизируем только X и Y. Поворот рисуется по углу прицела отдельно.</summary>
        static void ConfigureTransform(NetworkTransform nt, NetworkTransform.AuthorityModes mode)
        {
            nt.AuthorityMode = mode;
            nt.SyncPositionZ = false;
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleY = false;
            nt.SyncRotAngleZ = false;
            nt.SyncScaleX = false;
            nt.SyncScaleY = false;
            nt.SyncScaleZ = false;
            nt.Interpolate = true;
        }

        static GameObject SavePrefab(GameObject go)
        {
            string path = $"{Root}/Prefabs/{go.name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>Неоновое свечение, виньетка и лёгкая хроматическая аберрация: экран в духе VHS-восьмидесятых.</summary>
        static VolumeProfile MakePostProfile()
        {
            string path = Root + "/Settings/PostFx.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null)
                AssetDatabase.DeleteAsset(path);
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(1.3f);
            bloom.scatter.Override(0.65f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.33f);
            vignette.color.Override(new Color(0.12f, 0f, 0.1f));
            var ca = profile.Add<ChromaticAberration>(true);
            ca.intensity.Override(0.12f);
            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(12f);
            color.contrast.Override(8f);
            foreach (var c in profile.components)
                AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }
    }

    /// <summary>
    /// Настройки импорта для пиксель-арта: любой PNG в Resources/Sprites становится спрайтом
    /// 16 пикселей на метр, без сглаживания и сжатия. Художнику достаточно положить файл в папку.
    /// </summary>
    public class PixelSpriteImport : AssetPostprocessor
    {
        // Версия правил импорта: при изменении Unity переимпортирует спрайты сам.
        public override uint GetVersion() => 3;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Game/Resources/Sprites"))
                return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 16f;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.isReadable = false;
        }
    }
}
