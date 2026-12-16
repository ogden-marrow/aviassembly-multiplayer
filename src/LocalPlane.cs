using System.Collections.Generic;
using UnityEngine;

namespace AviassemblyMultiplayer
{
    /// <summary>Reads the player's own plane. Never changes it.</summary>
    public class LocalPlane
    {
        class Part
        {
            public Transform Transform;
            public Engine Engine;
            public Vector3 SentPosition;
            public Quaternion SentRotation;
            public float LastMoved = -100f;
        }

        readonly List<Part> parts = new List<Part>();
        int planeId;
        int poseCursor;

        public byte[] PlaneMessage { get; private set; }

        /// <summary>Forget the captured plane, so the next flight sends the plane as it is after editing.</summary>
        public void Reset() => PlaneMessage = null;

        public static int World
        {
            get
            {
                var mode = Singleton<GameManager>.Instance.gameModeData;
                // With airports on, every map type uses the same fixed campaign world.
                return mode.disableAirports ? (int)mode.mapType : -1;
            }
        }

        public static bool Flying
        {
            get
            {
                if (GameManager.gameMode != GameMode.Flying) return false;
                var game = Singleton<GameManager>.Instance;
                if (game == null || game.inMenu || game.Loading) return false;
                var plane = Singleton<PlaneContainer>.Instance;
                return plane != null && plane.FlightModeInitialized;
            }
        }

        /// <summary>Returns the state packet for this tick, or null when not flying.</summary>
        public byte[] Tick()
        {
            if (!Flying) { PlaneMessage = null; return null; }
            var plane = Singleton<PlaneContainer>.Instance;
            if (PlaneMessage == null) Capture(plane);

            var body = plane.GetComponent<Rigidbody>();
            var velocity = body != null ? body.linearVelocity : Vector3.zero;
            var state = new PlaneState
            {
                PlaneId = planeId,
                Time = Time.realtimeSinceStartupAsDouble,
                World = World,
                Visible = plane.gameObject.activeInHierarchy,
                // Physics moves in fixed steps; carry the position forward to this frame.
                Position = plane.transform.position + velocity * (Time.time - Time.fixedTime),
                Rotation = plane.transform.rotation,
                Velocity = Time.timeScale > 0f ? velocity : Vector3.zero,
                ActiveParts = new byte[(parts.Count + 7) / 8]
            };
            var throttles = new List<sbyte>();
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (p.Transform == null) continue;
                if (p.Transform.gameObject.activeSelf) state.ActiveParts[i / 8] |= (byte)(1 << (i % 8));
                if (p.Engine != null) throttles.Add((sbyte)Mathf.Clamp(p.Engine.currentThrottle * 100f, -127f, 127f));

                // Rotators swing parts around in flight. Repeat for a second, since packets can be lost.
                var position = p.Transform.localPosition;
                var rotation = p.Transform.localRotation;
                if ((position - p.SentPosition).sqrMagnitude > 1e-6f || Quaternion.Angle(rotation, p.SentRotation) > 0.1f)
                {
                    p.SentPosition = position; p.SentRotation = rotation; p.LastMoved = Time.unscaledTime;
                }
                if (Time.unscaledTime - p.LastMoved < 1f)
                    state.Moved.Add(new PartPose { Index = i, Position = position, Rotation = rotation });
            }
            state.Throttles = throttles.ToArray();
            return Protocol.WriteState(state, ref poseCursor);
        }

        void Capture(PlaneContainer plane)
        {
            parts.Clear();
            var data = Describe(plane, parts);
            planeId = Random.Range(int.MinValue, int.MaxValue);
            PlaneMessage = Protocol.WritePlane(MessageType.Plane, planeId, data);
            Plugin.Log.LogInfo($"Captured plane: {data.Count} parts, {PlaneMessage.Length} bytes");
        }

        static List<PartData> Describe(PlaneContainer plane, List<Part> found)
        {
            var data = new List<PartData>();
            foreach (Transform child in plane.transform)
            {
                var building = child.GetComponent<BuildingPart>();
                if (building == null || data.Count >= Protocol.MaxParts) continue;
                var d = new PartData
                {
                    Name = child.name.Replace("(Clone)", ""),
                    Position = child.localPosition, Rotation = child.localRotation, Scale = child.localScale,
                    Color = building.currentColor
                };
                var fuselage = child.GetComponent<ProceduralFuselage>();
                if (fuselage != null) { d.HasFuselage = true; d.Fuselage = fuselage.appliedTransform; }
                data.Add(d);
                found?.Add(new Part
                {
                    Transform = child,
                    Engine = child.GetComponentInChildren<Engine>(true),
                    SentPosition = child.localPosition, SentRotation = child.localRotation
                });
            }
            return data;
        }

        // The plane as it is being built in the hangar, so others can watch.
        byte[] lastWorkshop;
        float nextWorkshop, resendWorkshop;

        static bool Building
        {
            get
            {
                if (GameManager.gameMode != GameMode.Building) return false;
                var game = Singleton<GameManager>.Instance;
                return game != null && !game.inMenu && !game.Loading && Singleton<PlaneContainer>.Instance != null;
            }
        }

        /// <summary>A workshop message when the plane in the hangar changed, an empty one on leaving the hangar, else null.</summary>
        public byte[] WorkshopTick()
        {
            float now = Time.unscaledTime;
            if (now < nextWorkshop) return null;
            nextWorkshop = now + 0.25f;
            if (!Building)
            {
                if (lastWorkshop == null) return null;
                lastWorkshop = null;
                return Protocol.WritePlane(MessageType.Workshop, 0, new List<PartData>());
            }
            var message = Protocol.WritePlane(MessageType.Workshop, 0, Describe(Singleton<PlaneContainer>.Instance, null));
            // Repeated now and then, for players who arrive later.
            if (lastWorkshop != null && now < resendWorkshop && System.Linq.Enumerable.SequenceEqual(message, lastWorkshop)) return null;
            lastWorkshop = message;
            resendWorkshop = now + 5f;
            return message;
        }
    }
}
