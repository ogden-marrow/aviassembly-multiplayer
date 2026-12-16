using System.Collections.Generic;
using UnityEngine;

namespace AviassemblyMultiplayer
{
    /// <summary>A live picture of the plane another player is building in their hangar.</summary>
    public class WorkshopView
    {
        // Far from anything in any world, so the camera sees only the plane.
        static readonly Vector3 Stage = new Vector3(0f, -40000f, 0f);
        const float FrameTime = 1f / 20f;

        readonly RemotePlane model = new RemotePlane();
        Camera camera;
        GameObject light;
        Bounds bounds;
        float angle = 35f, nextFrame;

        public RenderTexture Picture { get; private set; }
        public bool HasPlane { get; private set; }
        public int Parts { get; private set; }
        public float Updated { get; private set; }

        public void Show(List<PartData> parts)
        {
            Updated = Time.unscaledTime;
            if (parts.Count == 0) { Hide(); return; }
            model.Build(0, parts);
            bounds = model.ShowStill(Stage);
            Parts = parts.Count;
            HasPlane = true;
            if (camera == null) MakeCamera();
        }

        void MakeCamera()
        {
            Picture = new RenderTexture(720, 450, 24) { name = "Workshop", antiAliasing = 4 };
            var o = new GameObject("Workshop Camera");
            Object.DontDestroyOnLoad(o);
            camera = o.AddComponent<Camera>();
            camera.enabled = false; // drawn by hand, a few times a second
            camera.targetTexture = Picture;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.80f, 0.84f, 0.88f);
            camera.fieldOfView = 35f;
            light = new GameObject("Workshop Light");
            Object.DontDestroyOnLoad(light);
            var l = light.AddComponent<Light>();
            l.type = LightType.Point;
            l.intensity = 2f;
        }

        /// <summary>Turns the camera slowly around the plane.</summary>
        public void Draw()
        {
            if (!HasPlane || camera == null || Time.unscaledTime < nextFrame) return;
            nextFrame = Time.unscaledTime + FrameTime;
            angle += 12f * FrameTime;
            float size = Mathf.Max(bounds.extents.magnitude, 1f);
            float distance = size / Mathf.Sin(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
            var direction = Quaternion.Euler(22f, angle, 0f) * Vector3.back;
            camera.transform.position = bounds.center + direction * distance;
            camera.transform.LookAt(bounds.center);
            camera.nearClipPlane = Mathf.Max(0.05f, distance - size * 2f);
            camera.farClipPlane = distance + size * 2f;
            var l = light.GetComponent<Light>();
            l.range = distance * 3f;
            light.transform.position = camera.transform.position + Vector3.up * size;
            camera.Render();
        }

        public void Hide()
        {
            model.Destroy();
            HasPlane = false;
            Parts = 0;
        }

        public void Destroy()
        {
            Hide();
            if (camera != null) Object.Destroy(camera.gameObject);
            if (light != null) Object.Destroy(light);
            if (Picture != null) Object.Destroy(Picture);
        }
    }
}
