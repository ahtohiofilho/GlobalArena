using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;
using NVector=System.Numerics.Vector3;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private sealed partial class PlayerRelief
    {
        private sealed record ShoreRock(PhysicalTacticalTileId Tile,StrategicEdgeId Edge,int Sample,
            Transform3D Transform,Color Tint);
        private readonly List<ShoreRock> _shoreRocks=new();
        private MultiMeshInstance3D? _shoreRockBatch;
        internal int ShoreRockCount=>_shoreRockBatch?.Multimesh.InstanceCount??0;
        private void ClearShoreRocks()=>_shoreRocks.Clear();

        private void AddShoreRock(PhysicalTacticalTileId tile,StrategicEdgeId edge,int sample,
            Vector3 a,Vector3 b,Vector3 c,float stage)
        {
            NVector N(Vector3 p)=>new(p.X,p.Y,p.Z);
            var site=SuefShoreRockPlacement.Read(N(a),N(b),N(c),stage);
            if(site is not { } s)return;
            var normal=(c-a).Cross(b-a);
            if(normal.LengthSquared()<1e-12f)return;
            if(normal.Y<0)normal=-normal;
            normal=normal.Normalized();
            var tangent=(b-a).Normalized();
            var perpendicular=tangent.Cross(normal).Normalized();
            if(perpendicular.LengthSquared()<0.5f)return;
            ulong key=unchecked(tile.FineStrategicCellId.Value*73856093UL+edge.Value*19349663UL+(ulong)sample*83492791UL);
            float angle=(key%360UL)*Mathf.Tau/360f;
            var axis=(tangent*Mathf.Cos(angle)+perpendicular*Mathf.Sin(angle)).Normalized();
            var basis=new Basis(axis,normal,axis.Cross(normal)).Scaled(Vector3.One*s.Radius);
            var tint=new Color("#8e887f").Lerp(new Color("#b1a79a"),(key%19UL)/18f);
            _shoreRocks.Add(new(tile,edge,sample,new Transform3D(basis,new Vector3(s.Ground.X,s.Ground.Y,s.Ground.Z)),tint));
        }

        private static Mesh CreateShoreRockMesh()
        {
            // Irregular low-poly boulder, flat face normals, embedded
            // base and asymmetric top. Every vertex stays in a unit ball.
            var tool=new SurfaceTool();tool.Begin(Mesh.PrimitiveType.Triangles);
            var low=new Vector3[5];var high=new Vector3[5];
            float[] radii={0.93f,0.75f,0.88f,0.67f,0.83f};
            for(int i=0;i<5;i++)
            {
                float a=i*Mathf.Tau/5f;
                low[i]=new Vector3(Mathf.Cos(a)*radii[i],-0.20f,Mathf.Sin(a)*radii[i]);
                float t=a+0.19f;
                high[i]=new Vector3(Mathf.Cos(t)*radii[i]*0.65f,0.43f+(i%3)*0.05f,
                    Mathf.Sin(t)*radii[i]*0.65f);
            }
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                var n=(c-a).Cross(b-a);
                if(n.Dot((a+b+c)/3f)<0){(b,c)=(c,b);n=-n;}
                n=n.Normalized();
                foreach(var v in new[]{a,b,c}){tool.SetNormal(n);tool.AddVertex(v);}
            }
            var bottom=new Vector3(0,-0.38f,0);var top=new Vector3(0.13f,0.77f,-0.09f);
            for(int i=0;i<5;i++)
            {
                int j=(i+1)%5;
                Face(bottom,low[j],low[i]);
                Face(low[i],low[j],high[j]);Face(low[i],high[j],high[i]);
                Face(top,high[i],high[j]);
            }
            return tool.Commit();
        }

        private void UploadShoreRocks()
        {
            if(_shoreRockBatch is null&&_shoreRocks.Count==0)return;
            _shoreRockBatch??=Batch(CreateShoreRockMesh(),
                new StandardMaterial3D{VertexColorUseAsAlbedo=true,Roughness=1f},true);
            var mm=_shoreRockBatch.Multimesh;mm.InstanceCount=_shoreRocks.Count;
            for(int i=0;i<_shoreRocks.Count;i++)
            {
                mm.SetInstanceTransform(i,_shoreRocks[i].Transform);
                mm.SetInstanceColor(i,_shoreRocks[i].Tint);
            }
        }

        internal void VerifyShoreRockSubmission()
        {
            if(_shoreRocks.Count==0||ShoreRockCount!=_shoreRocks.Count||
                _shoreRockBatch!.Multimesh.Mesh is null||
                _shoreRocks.Select(r=>(r.Tile,r.Edge,r.Sample)).Distinct().Count()!=_shoreRocks.Count)
                throw new InvalidOperationException("Invalid coastal rock batch.");
        }

        internal string ShoreRockWitness()
        {
            // Compare deterministic placement and shape transforms in
            // exactly the same camera frame, not a screen capture.
            return string.Join("|",_shoreRocks.Select(r=>$"{r.Tile.FineStrategicCellId.Value}/{r.Edge.Value}/{r.Sample}/{r.Transform}/{r.Tint}"));
        }
    }
}
