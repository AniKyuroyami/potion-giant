using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PotionGiant.EditorTools
{
    /// <summary>Order 200. The first-person player: body, head pivot, camera and listener, saved as the Player prefab.</summary>
    public class PlayerPart : IScenePart
    {
        public int Order { get { return 200; } }
        public bool AppliesTo(SceneKind kind) { return kind == SceneKind.Game; }

        public void Build(SceneContext ctx)
        {
            GameObject player = ctx.Create("Player", ctx.actors);
            player.layer = SceneContext.Layer(GameLayers.Player);
            player.tag = "Player";
            Vector3 spawn = RegionMap.Point(Region.Village, RegionMap.SpawnRadius);
            player.transform.SetPositionAndRotation(spawn + Vector3.up * 0.1f, Quaternion.LookRotation(new Vector3(-spawn.x, 0f, -spawn.z)));

            var body = player.AddComponent<CharacterController>();
            body.height = 1.8f;
            body.radius = 0.35f;
            body.center = new Vector3(0f, 0.9f, 0f);
            body.slopeLimit = 50f;
            body.stepOffset = 0.5f;
            body.skinWidth = 0.035f;
            body.minMoveDistance = 0f;

            GameObject head = ctx.Create("Head", player.transform);
            head.layer = player.layer;
            head.transform.localPosition = new Vector3(0f, 1.65f, 0f);

            GameObject camGo = ctx.Create("Player Camera", head.transform);
            camGo.layer = player.layer;
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 500f;
            cam.fieldOfView = 75f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.backgroundColor = RenderSettings.fogColor;
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camGo.AddComponent<AudioListener>();

            var health = player.AddComponent<PlayerHealth>();
            var status = player.AddComponent<PlayerStatus>();
            var rig = player.AddComponent<PlayerCameraRig>();
            rig.head = head.transform;
            rig.cam = cam;
            var controller = player.AddComponent<PlayerController>();
            controller.body = body;
            controller.health = health;
            controller.status = status;
            controller.rig = rig;
            controller.footsteps = player.AddComponent<PlayerFootsteps>();
            controller.arms = BuildArms(ctx, player, rig, camGo.transform);

            SceneContext.SavePrefabConnected(player, "Player");
            ctx.player = player;
            ctx.mainCamera = cam;
        }

        /// <summary>The player's own arms from Assets/Map/PlayerArms.fbx (Tools/blender/export_arms.py), hung under the camera.</summary>
        static PlayerArms BuildArms(SceneContext ctx, GameObject player, PlayerCameraRig rig, Transform camera)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Map/PlayerArms.fbx");
            if (model == null)
            {
                Debug.LogWarning("[PG] PlayerPart: Assets/Map/PlayerArms.fbx is missing, the player has no visible arms.");
                return null;
            }
            var arms = player.AddComponent<PlayerArms>();
            arms.rig = rig;
            Transform group = ctx.Create("Arms", camera).transform;
            arms.left = Arm(ctx, model, "Arm Left", group);
            arms.right = Arm(ctx, model, "Arm Right", group);
            foreach (Transform t in group.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = player.layer;
            foreach (Renderer r in group.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return arms;
        }

        static Transform Arm(SceneContext ctx, GameObject model, string name, Transform parent)
        {
            Transform source = null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                if (t.name == name) source = t;
            if (source == null)
            {
                Debug.LogError("[PG] PlayerPart: no object called '" + name + "' in PlayerArms.fbx.");
                return null;
            }
            Transform pivot = ctx.Create(name + " Pivot", parent).transform;
            GameObject mesh = Object.Instantiate(source.gameObject, pivot);
            mesh.name = name;
            mesh.transform.localPosition = Vector3.zero;      // keeps the rotation and scale the model was imported with
            pivot.localPosition = new Vector3(name == "Arm Left" ? -0.27f : 0.27f, -0.43f, 0.06f);
            pivot.localRotation = Quaternion.Euler(-9f, name == "Arm Left" ? 11f : -11f, 0f);
            return pivot;
        }
    }
}
