// Temporary export helper for the offline viewer. Run only in the isolated review copy.
using System;
using System.IO;
using System.Linq;
using RtsDemo.Presentation;
using UnityEngine;
using UnityEditor;
using Object = UnityEngine.Object;
using Study = RtsDemo.Presentation.AtlasColossusStudyAppearance;

namespace RtsDemo.Editor
{
    public static class Atlas122Web
    {
        public static void Export()
        {
            if (!File.Exists(".atlas-122")) throw new InvalidOperationException("Use the review copy");
            var path = Path.GetFullPath("../Stage");
            Directory.CreateDirectory(path);
            var colossus = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/122").GetComponent<Study>());
            try
            {
                colossus.Apply(default, UnitDetail.Lod0);
                using var stream = new BinaryWriter(File.Create(Path.Combine(path, "colossus.bin")));
                stream.Write(12204);
                stream.Write(colossus.Details.Length);
                var pivots = colossus.Details.Select(d => d.Filter.transform).ToArray();
                foreach (var d in colossus.Details)
                {
                    var t = d.Filter.transform;
                    stream.Write(t.name);
                    stream.Write(Array.IndexOf(pivots,t.parent));
                    WritePoint(stream,t.localPosition * 4);
                    WriteMesh(stream,d.Filter.sharedMesh,4,Matrix4x4.identity);
                    WriteMesh(stream,d.Simplified,4,Matrix4x4.identity);
                    WriteMesh(stream,d.Silhouette,4,Matrix4x4.identity);
                }
                stream.Write(colossus.Sockets.Length);
                foreach (var pt in colossus.Sockets)
                {
                    stream.Write(pt.name);
                    stream.Write(Array.IndexOf(pivots,pt.parent));
                    WritePoint(stream,pt.localPosition*4);
                }
                const int frames = 360;
                var studies = (Study.Study[])Enum.GetValues(typeof(Study.Study));
                stream.Write(studies.Length);
                stream.Write(frames+1);
                foreach (var study in studies)
                {
                    stream.Write(study.ToString());
                    for (int j=0; j<=frames; j++)
                    {
                        var p = Study.Sample(j/(float)frames,study);
                        stream.Write(p.Travel);
                        stream.Write(p.TurnRadians);
                        p.Travel = p.TurnRadians = 0;
                        colossus.Apply(p,UnitDetail.Lod0);
                        foreach (var t in pivots)
                        {
                            WritePoint(stream,t.localPosition*4);
                            var r=t.localRotation;
                            stream.Write(r.x); stream.Write(-r.y); stream.Write(-r.z); stream.Write(r.w);
                        }
                    }
                }
                Debug.Log("Atlas 122 exported " + stream.BaseStream.Length + " B / " + pivots.Length + " links");
            }
            finally { Object.DestroyImmediate(colossus.gameObject); }

            foreach (ushort id in new ushort[]{111,113,123,124,102,115,116,108})
            {
                var template=Resources.Load<GameObject>("UnitArtStudies/"+id) ?? Resources.Load<GameObject>("UnitAppearances/"+id);
                var unit=Object.Instantiate(template.GetComponent<UnitAppearance>());
                try
                {
                    unit.Pose(new UnitMotion { GroundNormal=Vector3.up });
                    using var file=new BinaryWriter(File.Create(Path.Combine(path,id+".bin")));
                    file.Write(unit.Details.Length);
                    foreach(var d in unit.Details)
                    {
                        var matrix = unit.transform.worldToLocalMatrix*d.Filter.transform.localToWorldMatrix;
                        var mesh=d.Filter.sharedMesh;
                        if (mesh == null) throw new InvalidOperationException("Missing comparator "+id);
                        WriteMesh(file,mesh,1,matrix);
                    }
                    Debug.Log($"Comparator {id} parts {unit.Details.Length}");
                }
                finally { Object.DestroyImmediate(unit.gameObject); }
            }
        }

        static void WritePoint(BinaryWriter file,Vector3 p)
        {
            file.Write(-p.x);file.Write(p.y);file.Write(p.z);
        }

        static void WriteMesh(BinaryWriter file, Mesh mesh, float scale, Matrix4x4 fromMesh)
        {
            var points=mesh.vertices;
            var uv=mesh.uv;
            var paint=mesh.uv2;
            var links=mesh.uv3;
            file.Write(points.Length);
            if (points.Length>=65536 || paint.Length!=points.Length) throw new InvalidDataException(mesh.name);
            for (int i=0;i<points.Length;i++)
            {
                WritePoint(file,fromMesh.MultiplyPoint3x4(points[i])*scale);
                file.Write((ushort)Mathf.RoundToInt(65535*Mathf.Clamp01(uv[i].x)));
                file.Write((ushort)Mathf.RoundToInt(65535*Mathf.Clamp01(uv[i].y)));
                file.Write((byte)Mathf.FloorToInt(paint[i].x*16));
                file.Write((byte)Mathf.RoundToInt(paint[i].y));
                file.Write((byte)(links.Length>0 ? Mathf.FloorToInt(links[i].x*64) : 255));
            }
            var triangles=mesh.triangles;
            file.Write(triangles.Length);
            for (int j=0;j<triangles.Length;j+=3)
            {
                file.Write((ushort)triangles[j]);file.Write((ushort)triangles[j+2]);file.Write((ushort)triangles[j+1]);
            }
        }
    }
}
