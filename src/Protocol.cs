using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace AviassemblyMultiplayer
{
    public enum MessageType : byte { Plane = 1, State = 2, RequestPlane = 3, OfferSave = 4, RequestSave = 5, Save = 6, Change = 7, StopSharing = 8, Lobby = 9, Workshop = 10 }

    public struct PartData
    {
        public string Name;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
        public Color Color;
        public bool HasFuselage;
        public ProceduralFuselageTransform Fuselage;
    }

    public struct PartPose
    {
        public int Index;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    public class PlaneState
    {
        public int PlaneId;
        public double Time;
        public int World;
        public bool Visible;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public byte[] ActiveParts = Array.Empty<byte>();
        public sbyte[] Throttles = Array.Empty<sbyte>();
        public List<PartPose> Moved = new List<PartPose>();

        public bool IsActive(int part) => part / 8 < ActiveParts.Length && (ActiveParts[part / 8] >> (part % 8) & 1) != 0;
    }

    /// <summary>Wire format. Everything read here comes from another player, so every size is bounded.</summary>
    public static class Protocol
    {
        public const string Version = "6";
        public const int MaxParts = 4000;
        // Steam drops unreliable packets above 1200 bytes.
        public const int MaxStateBytes = 1150;
        const int PoseBytes = 2 + 12 + 16;
        const int MaxPlaneBytes = 4 * 1024 * 1024;

        public static byte[] RequestPlane() => new[] { (byte)MessageType.RequestPlane };

        public static byte[] WritePlane(MessageType type, int id, List<PartData> parts)
        {
            using var ms = new MemoryStream();
            ms.WriteByte((byte)type);
            using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
            using (var w = new BinaryWriter(gz))
            {
                w.Write(id);
                w.Write(parts.Count);
                foreach (var p in parts)
                {
                    w.Write(p.Name);
                    Write(w, p.Position); Write(w, p.Rotation); Write(w, p.Scale);
                    w.Write(p.Color.r); w.Write(p.Color.g); w.Write(p.Color.b); w.Write(p.Color.a);
                    w.Write(p.HasFuselage);
                    if (p.HasFuselage) { Write(w, p.Fuselage.side1); Write(w, p.Fuselage.side2); }
                }
            }
            return ms.ToArray();
        }

        public static List<PartData> ReadPlane(byte[] data, out int id)
        {
            using var r = new BinaryReader(new MemoryStream(Unzip(data, 1, MaxPlaneBytes)));
            id = r.ReadInt32();
            int count = r.ReadInt32();
            if (count < 0 || count > MaxParts) throw new InvalidDataException("bad part count " + count);
            var parts = new List<PartData>(count);
            for (int i = 0; i < count; i++)
            {
                var p = new PartData
                {
                    Name = r.ReadString(),
                    Position = ReadVector3(r), Rotation = ReadQuaternion(r), Scale = ReadVector3(r),
                    Color = new Color(ReadFloat(r), ReadFloat(r), ReadFloat(r), ReadFloat(r)),
                    HasFuselage = r.ReadBoolean()
                };
                if (p.HasFuselage) { p.Fuselage.side1 = ReadSide(r); p.Fuselage.side2 = ReadSide(r); }
                parts.Add(p);
            }
            return parts;
        }

        public static byte[] WriteState(PlaneState s, ref int poseCursor)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write((byte)MessageType.State);
            w.Write(s.PlaneId);
            w.Write(s.Time);
            w.Write(s.World);
            w.Write(s.Visible);
            Write(w, s.Position); Write(w, s.Rotation); Write(w, s.Velocity);
            w.Write((ushort)s.ActiveParts.Length); w.Write(s.ActiveParts);
            int throttles = Mathf.Min(s.Throttles.Length, 200);
            w.Write((byte)throttles);
            for (int i = 0; i < throttles; i++) w.Write(s.Throttles[i]);
            // Whatever does not fit goes out in the next packets.
            int room = Mathf.Clamp((MaxStateBytes - (int)ms.Length - 1) / PoseBytes, 0, 255);
            int count = Mathf.Min(room, s.Moved.Count);
            w.Write((byte)count);
            for (int i = 0; i < count; i++)
            {
                var pose = s.Moved[(poseCursor + i) % s.Moved.Count];
                w.Write((ushort)pose.Index); Write(w, pose.Position); Write(w, pose.Rotation);
            }
            poseCursor = s.Moved.Count == 0 ? 0 : (poseCursor + count) % s.Moved.Count;
            return ms.ToArray();
        }

        public static PlaneState ReadState(byte[] data, int length)
        {
            using var r = new BinaryReader(new MemoryStream(data, 1, length - 1));
            var s = new PlaneState { PlaneId = r.ReadInt32(), Time = r.ReadDouble(), World = r.ReadInt32(), Visible = r.ReadBoolean() };
            if (double.IsNaN(s.Time) || double.IsInfinity(s.Time)) throw new InvalidDataException("bad time");
            s.Position = ReadVector3(r); s.Rotation = ReadQuaternion(r); s.Velocity = ReadVector3(r);
            s.ActiveParts = r.ReadBytes(r.ReadUInt16());
            s.Throttles = new sbyte[r.ReadByte()];
            for (int i = 0; i < s.Throttles.Length; i++) s.Throttles[i] = r.ReadSByte();
            int moved = r.ReadByte();
            for (int i = 0; i < moved; i++)
                s.Moved.Add(new PartPose { Index = r.ReadUInt16(), Position = ReadVector3(r), Rotation = ReadQuaternion(r) });
            return s;
        }

        public static byte[] Unzip(byte[] data, int start, int limit)
        {
            using var raw = new MemoryStream();
            using var gz = new GZipStream(new MemoryStream(data, start, data.Length - start), CompressionMode.Decompress);
            var buffer = new byte[16384];
            int n;
            while ((n = gz.Read(buffer, 0, buffer.Length)) > 0)
            {
                raw.Write(buffer, 0, n);
                if (raw.Length > limit) throw new InvalidDataException("packet too large");
            }
            return raw.ToArray();
        }

        static void Write(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static void Write(BinaryWriter w, Quaternion q) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
        static void Write(BinaryWriter w, ProceduralFuselageSide s)
        {
            w.Write(s.radius.x); w.Write(s.radius.y);
            w.Write(s.roundness.x); w.Write(s.roundness.y); w.Write(s.roundness.z); w.Write(s.roundness.w);
            Write(w, s.lengthOffset);
            w.Write(s.hallowness);
        }

        public static float ReadFloat(BinaryReader r)
        {
            float f = r.ReadSingle();
            if (float.IsNaN(f) || float.IsInfinity(f)) throw new InvalidDataException("bad number");
            return f;
        }
        static Vector3 ReadVector3(BinaryReader r) => new Vector3(ReadFloat(r), ReadFloat(r), ReadFloat(r));
        static Quaternion ReadQuaternion(BinaryReader r) => Quaternion.Normalize(new Quaternion(ReadFloat(r), ReadFloat(r), ReadFloat(r), ReadFloat(r)));
        static ProceduralFuselageSide ReadSide(BinaryReader r) => new ProceduralFuselageSide
        {
            radius = new Vector2(ReadFloat(r), ReadFloat(r)),
            roundness = new Vector4(ReadFloat(r), ReadFloat(r), ReadFloat(r), ReadFloat(r)),
            lengthOffset = ReadVector3(r),
            hallowness = ReadFloat(r)
        };
    }
}
