using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // One straight piece of liana, repeated and bent into sagging ropes when a map is built.
    // The piece runs along +Z from 0 to its length, in metres, with its core on the Z axis.
    public static class LianaKit
    {
        internal readonly struct Span
        {
            public readonly float Length, Sag;
            public Span(float length, float sag) { Length = length; Sag = sag; }
        }
        // Real gaps between trees are matched to the nearest shape and stretched the last bit.
        internal static readonly Span[] Spans = {
            new Span(5.5f,.7f), new Span(5.5f,1.5f), new Span(7.5f,1f), new Span(7.5f,2.1f),
            new Span(10f,1.3f), new Span(10f,2.7f), new Span(13.5f,1.7f), new Span(13.5f,3.4f),
            new Span(18f,2.2f), new Span(23f,2.6f), new Span(29f,3.2f)
        };
        internal static readonly float[] Drops = { 1.3f, 2.4f };

        internal static Mesh Rope(Mesh piece, float pieceLength, int index)
        {
            return Sweep(piece,pieceLength,"Liana_"+index,t => RopePoint(index,t),1);
        }
        // Where the middle of a rope or a loose end is, from 0 at one end to 1 at the other.
        internal static Vector3 RopePoint(int index, float t)
        {
            var span = Spans[index]; float phase = index*1.7f;
            return new Vector3(
                span.Length*.02f*Mathf.Sin(2*Mathf.PI*t)*Mathf.Cos(phase)+.05f*Mathf.Sin(6*Mathf.PI*t),
                -span.Sag*4*t*(1-t)+.05f*Mathf.Sin(4*Mathf.PI*t+phase)*Mathf.Sin(Mathf.PI*t), span.Length*t);
        }
        internal static Vector3 DropPoint(int index, float t) => new Vector3(
            .09f*Mathf.Sin(5*t+index)-.09f*Mathf.Sin(index),-Drops[index]*t,.07f*Mathf.Sin(4*t));
        // A vine along any curve.
        internal static Mesh Strand(Mesh piece, float pieceLength, string name, Func<float,Vector3> curve, float thick) => Sweep(piece,pieceLength,name,curve,1,thick);
        internal static Mesh Drop(Mesh piece, float pieceLength, int index)
        {
            return Sweep(piece,pieceLength,"LianaDrop_"+index,t => DropPoint(index,t),.35f);
        }

        // Trunk radii of the coils that hold each end. The coil passes +Z, where the liana leaves, at half its turns.
        internal static readonly float[] Coils = { .4f, .75f, 1.05f, 1.45f };
        internal static Mesh Coil(Mesh piece, float pieceLength, int index)
        {
            float radius = Coils[index];
            return Sweep(piece,pieceLength,"LianaCoil_"+index,t => {
                float a = (t-.5f)*2.5f*Mathf.PI;
                return new Vector3(radius*Mathf.Sin(a),.55f*(t-.5f)+.06f*Mathf.Sin(3*a),radius*Mathf.Cos(a));
            },.7f);
        }

        private static Mesh Sweep(Mesh piece, float length, string name, Func<float,Vector3> curve, float tip, float thick = 1)
        {
            const int steps = 96;
            var points = new Vector3[steps+1];
            var arc = new float[steps+1];
            for (int i = 0; i <= steps; i++)
            {
                points[i] = curve((float)i/steps);
                if (i > 0) arc[i] = arc[i-1]+Vector3.Distance(points[i-1],points[i]);
            }
            float total = arc[steps];
            var v = piece.vertices; var n = piece.normals; var uv = piece.uv;
            // Leaves may reach past the ends, so the length is given instead of measured.
            int copies = Mathf.Max(1,Mathf.RoundToInt(total/length));
            float pitch = total/copies;
            var vertices = new List<Vector3>(v.Length*copies);
            var normals = new List<Vector3>(v.Length*copies);
            var uvs = new List<Vector2>(v.Length*copies);
            for (int c = 0; c < copies; c++)
            {
                // Turned copies hide the repeat. Thirds keep the three twisted strands lined up.
                var roll = Quaternion.Euler(0,0,120*c);
                for (int i = 0; i < v.Length; i++)
                {
                    float s = (c+v[i].z/length)*pitch;
                    int k = Array.BinarySearch(arc,s);
                    if (k < 0) k = ~k-1;
                    k = Mathf.Clamp(k,0,steps-1);
                    float f = (s-arc[k])/(arc[k+1]-arc[k]);
                    var forward = Vector3.Slerp(Tangent(points,k),Tangent(points,k+1),f);
                    var turn = Quaternion.LookRotation(forward,Mathf.Abs(forward.y) > .9f ? Vector3.right : Vector3.up)*roll;
                    float width = thick*Mathf.Lerp(1,tip,s/total);
                    vertices.Add(Vector3.LerpUnclamped(points[k],points[k+1],f)+turn*new Vector3(v[i].x*width,v[i].y*width,0));
                    normals.Add(turn*n[i]);
                    uvs.Add(uv.Length > 0 ? uv[i] : Vector2.zero);
                }
            }
            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,uvs);
            mesh.subMeshCount = piece.subMeshCount;
            for (int sub = 0; sub < piece.subMeshCount; sub++)
            {
                var source = piece.GetTriangles(sub);
                var triangles = new List<int>(source.Length*copies);
                for (int c = 0; c < copies; c++)
                    foreach (int t in source) triangles.Add(t+c*v.Length);
                mesh.SetTriangles(triangles,sub);
            }
            mesh.RecalculateBounds();
            return mesh;
        }
        private static Vector3 Tangent(Vector3[] p, int i) =>
            (p[Mathf.Min(i+1,p.Length-1)]-p[Mathf.Max(i-1,0)]).normalized;

        // Stand-in piece: three twisted woody strands (submesh 0) with leaves (submesh 1).
        public static readonly string[] PieceColors = { "493D30", "38573B" };
        public const float PieceLength = 2.1f;
        public static Mesh Piece()
        {
            const float length = PieceLength;
            const int rings = 14, sides = 6;
            var v = new List<Vector3>(); var bark = new List<int>(); var leaf = new List<int>();
            for (int strand = 0; strand < 3; strand++)
            for (int i = 0; i <= rings; i++)
            {
                float t = (float)i/rings, a = 2*Mathf.PI*(t+strand/3f);
                var center = new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*.042f+Vector3.forward*(t*length);
                for (int j = 0; j < sides; j++)
                {
                    float b = 2*Mathf.PI*j/sides;
                    v.Add(center+new Vector3(Mathf.Cos(b),Mathf.Sin(b),0)*(.047f-.007f*strand));
                    if (i == 0) continue;
                    int k = v.Count-1, next = k-j+(j+1)%sides;
                    bark.AddRange(new[] { k-sides,next-sides,next, k-sides,next,k });
                }
            }
            var rng = new LayoutRandom(1,400);
            // Long folded leaves that lie along the vine in small bunches.
            for (int i = 0; i < 18; i++)
            {
                float a = i*2.4f, size = rng.Range(.26f,.44f), way = i%2 == 0 ? 1 : -1;
                var outward = new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                var root = outward*.06f+Vector3.forward*((i/3+.5f+.12f*(i%3-1))/6*length);
                var reach = (outward*rng.Range(.55f,.9f)+Vector3.forward*way).normalized*size;
                var side = Vector3.Cross(reach,outward).normalized*size*.2f;
                int k = v.Count;
                for (int j = 0; j <= 4; j++)
                {
                    float t = j/4f, w = Mathf.Sin(Mathf.PI*Mathf.Pow(t,.75f))+.02f;
                    var mid = root+reach*t+outward*(.16f*size*Mathf.Sin(Mathf.PI*t));
                    v.Add(mid-side*w-outward*(.05f*size*w)); v.Add(mid); v.Add(mid+side*w-outward*(.05f*size*w));
                    if (j == 0) continue;
                    int q = k+j*3;
                    leaf.AddRange(new[] { q-3,q,q+1, q-3,q+1,q-2, q-2,q+1,q+2, q-2,q+2,q-1 });
                }
            }
            var mesh = new Mesh { name = "LianaPiecePlaceholder", subMeshCount = 2 };
            mesh.SetVertices(v);
            mesh.SetTriangles(bark,0);
            mesh.SetTriangles(leaf,1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
