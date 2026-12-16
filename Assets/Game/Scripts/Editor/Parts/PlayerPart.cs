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
            Vector3 spawn = RegionMap.Point(Region.Village, 26.5f);
            player.transform.SetPositionAndRotation(spawn + Vector3.up * 0.1f, Quaternion.LookRotation(new Vector3(-spawn.x, 0f, -spawn.z)));

            var body = player.AddComponent<CharacterController>();
            body.height = 1.8f;
            body.radius = 0.35f;
            body.center = new Vector3(0f, 0.9f, 0f);
            body.slopeLimit = 50f;
            body.stepOffset = 0.4f;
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

            SceneContext.SavePrefabConnected(player, "Player");
            ctx.player = player;
            ctx.mainCamera = cam;
        }
    }
}
