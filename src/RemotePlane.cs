using System.Collections.Generic;
using UnityEngine;

namespace AviassemblyMultiplayer
{
    /// <summary>A visual-only copy of another player's plane: no physics, colliders or game scripts.</summary>
    public class RemotePlane
    {
        const double Delay = 0.12;
        const double MaxExtrapolation = 1.0;

        class Propeller { public Transform Transform; public float Speed; public float Throttle; }

        static Dictionary<string, GameObject> prefabs;

        readonly List<PlaneState> states = new List<PlaneState>();
        readonly List<Object> owned = new List<Object>();
        readonly List<Propeller> propellers = new List<Propeller>();
        Transform[] parts = System.Array.Empty<Transform>();
        PartPose[] targets = System.Array.Empty<PartPose>();
        GameObject root;
        int planeId;
        bool hasPlane;
        double clockOffset;
        double newestTime = double.MinValue;
        float lastReceived = -100f;

        public Vector3 Offset;
        public int World { get; private set; }
        public int PartCount => parts.Length;
        public bool Shown => root != null && root.activeSelf;
        public bool Crashed => hasPlane && states.Count > 0 && !states[states.Count - 1].Visible;
        public bool Flying => Time.unscaledTime - lastReceived < 3f;
        /// <summary>Where this player is, for the map. Known even before their plane has been built here.</summary>
        public bool OnMap => Flying && states.Count > 0 && states[states.Count - 1].Visible;
        public Vector3 MapPosition => states.Count == 0 ? Vector3.zero : states[states.Count - 1].Position + states[states.Count - 1].Rotation * Offset;
        public Vector3 MapForward => states.Count == 0 ? Vector3.forward : states[states.Count - 1].Rotation * Vector3.forward;
        public Vector3 Position => root != null ? root.transform.position : Vector3.zero;

        /// <summary>Shows the model standing still, away from the game, for the workshop view.</summary>
        public Bounds ShowStill(Vector3 where)
        {
            var bounds = new Bounds(where, Vector3.one);
            if (root == null) return bounds;
            root.transform.SetPositionAndRotation(where, Quaternion.identity);
            root.SetActive(true);
            bool first = true;
            // Meshes only: effects and trails can be far larger than the plane.
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (first) { bounds = r.bounds; first = false; }
                else bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        public bool Needs(int id) => !hasPlane || planeId != id;

        public void Build(int id, List<PartData> data)
        {
            DestroyModel();
            if (prefabs == null || prefabs.Count == 0)
            {
                prefabs = new Dictionary<string, GameObject>();
                foreach (var prefab in PartPrefabs.GetAllPrefabs())
                    if (prefab != null) prefabs[prefab.name] = prefab;
            }
            root = new GameObject("RemotePlane");
            Object.DontDestroyOnLoad(root);
            // Built while inactive, so no game script on a part ever gets to run.
            root.SetActive(false);
            parts = new Transform[data.Count];
            targets = new PartPose[data.Count];
            for (int i = 0; i < data.Count; i++)
            {
                var d = data[i];
                targets[i] = new PartPose { Index = i, Position = d.Position, Rotation = d.Rotation };
                if (!prefabs.TryGetValue(d.Name, out var prefab))
                {
                    Plugin.Log.LogWarning("Unknown part from another player: " + d.Name);
                    continue;
                }
                var part = Object.Instantiate(prefab, root.transform);
                part.SetActive(true);
                part.transform.localPosition = d.Position;
                part.transform.localRotation = d.Rotation;
                part.transform.localScale = d.Scale;
                parts[i] = part.transform;
                if (d.HasFuselage) BuildFuselage(part, d.Fuselage);
                Paint(part, d.Color);
                if (part.GetComponentInChildren<Engine>(true) != null)
                {
                    var visual = part.GetComponentInChildren<PropellerVisual>(true);
                    propellers.Add(new Propeller { Transform = visual?.propeller, Speed = visual != null ? visual.propSpeed : 0f });
                }
                Strip(part);
            }
            planeId = id;
            hasPlane = true;
            states.Clear();
        }

        void BuildFuselage(GameObject part, ProceduralFuselageTransform shape)
        {
            var mesh = part.GetComponent<ProceduralFuselageMesh>();
            if (mesh == null) return;
            mesh.Init();
            mesh.UpdateMesh(shape);
            mesh.UpdateBounds();
            owned.Add(part.GetComponent<MeshFilter>().sharedMesh);
        }

        void Paint(GameObject part, Color color)
        {
            foreach (var paint in part.GetComponentsInChildren<PaintableRenderer>(true))
            {
                var materials = paint.GetComponent<MeshRenderer>().materials;
                owned.AddRange(materials);
                if (paint.paintableMaterialIndex < materials.Length) materials[paint.paintableMaterialIndex].SetColor("_Color", color);
            }
        }

        static void Strip(GameObject part)
        {
            // Unity refuses to remove a component another one requires.
            foreach (var fuselage in part.GetComponentsInChildren<ProceduralFuselage>(true)) Object.DestroyImmediate(fuselage);
            foreach (var particle in part.GetComponentsInChildren<EngineParticle>(true)) Object.DestroyImmediate(particle);
            var components = part.GetComponentsInChildren<Component>(true);
            for (int i = components.Length - 1; i >= 0; i--)
            {
                var c = components[i];
                if (c is MonoBehaviour || c is Collider || c is Joint || c is AudioSource || c is Camera || c is AudioListener || c is ParticleSystemRenderer)
                    Object.DestroyImmediate(c);
            }
            foreach (var body in part.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(body);
            foreach (var particles in part.GetComponentsInChildren<ParticleSystem>(true)) Object.DestroyImmediate(particles);
        }

        public void AddState(PlaneState s)
        {
            if (s.Time <= newestTime && newestTime - s.Time < 10) return; // late or duplicated
            double now = Time.realtimeSinceStartupAsDouble;
            double offset = now - s.Time;
            // Follow the fastest packets; drift back slowly so clock skew cannot build up.
            if (states.Count == 0 || offset < clockOffset || offset - clockOffset > 1) clockOffset = offset;
            else clockOffset += (offset - clockOffset) * 0.01;
            newestTime = s.Time;
            lastReceived = Time.unscaledTime;
            World = s.World;

            if (hasPlane && s.PlaneId == planeId)
            {
                foreach (var pose in s.Moved)
                    if (pose.Index < targets.Length) targets[pose.Index] = pose;
                for (int i = 0; i < propellers.Count && i < s.Throttles.Length; i++) propellers[i].Throttle = s.Throttles[i] / 100f;
                if (states.Count > 0) ShowLosses(states[states.Count - 1], s);
                for (int i = 0; i < parts.Length; i++)
                    if (parts[i] != null && parts[i].gameObject.activeSelf != s.IsActive(i)) parts[i].gameObject.SetActive(s.IsActive(i));
            }
            states.Add(s);
            if (states.Count > 40) states.RemoveAt(0);
        }

        void ShowLosses(PlaneState before, PlaneState after)
        {
            if (!Shown) return;
            Vector3? where = null;
            if (before.Visible && !after.Visible) where = root.transform.position;
            for (int i = 0; i < parts.Length && where == null; i++)
                if (parts[i] != null && before.IsActive(i) && !after.IsActive(i)) where = parts[i].position;
            if (where == null) return;
            var exploder = Singleton<PartExploder>.Instance;
            if (exploder == null || exploder.explosionParticlePrefab == null) return;
            var effect = Object.Instantiate(exploder.explosionParticlePrefab, where.Value, Quaternion.identity);
            effect.transform.localScale = Vector3.one * 0.1f;
            Object.Destroy(effect, 5f);
        }

        public void Update(bool localFlying, int localWorld)
        {
            if (root == null) return;
            var newest = states.Count > 0 ? states[states.Count - 1] : null;
            // Hidden while a newly edited plane is on its way, rather than showing the old one.
            bool show = localFlying && hasPlane && Flying && newest != null && newest.PlaneId == planeId && World == localWorld && newest.Visible;
            if (root.activeSelf != show) root.SetActive(show);
            if (!show) return;

            double t = Time.realtimeSinceStartupAsDouble - clockOffset - Delay;
            while (states.Count > 2 && states[1].Time <= t) states.RemoveAt(0);
            var a = states[0];
            Vector3 position; Quaternion rotation;
            if (states.Count > 1 && t < states[1].Time)
            {
                var b = states[1];
                float span = (float)(b.Time - a.Time);
                float k = Mathf.Clamp01((float)(t - a.Time) / span);
                // Big gaps are respawns, not flight.
                if ((b.Position - a.Position).magnitude > 50f + (a.Velocity.magnitude + b.Velocity.magnitude) * span) k = 1f;
                position = Vector3.Lerp(a.Position, b.Position, k);
                rotation = Quaternion.Slerp(a.Rotation, b.Rotation, k);
            }
            else
            {
                var last = states[states.Count - 1];
                position = last.Position + last.Velocity * Mathf.Clamp((float)(t - last.Time), 0f, (float)MaxExtrapolation);
                rotation = last.Rotation;
            }
            root.transform.SetPositionAndRotation(position + rotation * Offset, rotation);

            float blend = 1f - Mathf.Exp(-15f * Time.unscaledDeltaTime);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                parts[i].localPosition = Vector3.Lerp(parts[i].localPosition, targets[i].Position, blend);
                parts[i].localRotation = Quaternion.Slerp(parts[i].localRotation, targets[i].Rotation, blend);
            }
            foreach (var p in propellers)
                if (p.Transform != null) p.Transform.rotation *= Quaternion.Euler(p.Throttle * p.Speed * Time.deltaTime, 0f, 0f);
        }

        void DestroyModel()
        {
            if (root != null) Object.Destroy(root);
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
            propellers.Clear();
            parts = System.Array.Empty<Transform>();
            hasPlane = false;
        }

        public void Destroy() => DestroyModel();
    }
}
