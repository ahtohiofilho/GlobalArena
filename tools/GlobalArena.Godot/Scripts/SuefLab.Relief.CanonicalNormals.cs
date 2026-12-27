using Godot;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private sealed partial class PlayerRelief
    {
        // Diagnostic only. An oriented face in (canonical anchor, local
        // height) space has two vector-valued area coefficients. Project
        // their sum before normalizing, exactly as the shared normal field
        // sums oriented triangle areas. Do not change runtime lighting yet:
        // canonical seam identity can differ from rounded local vertices.
        private readonly record struct NormalCoefficients(Vector3 H,Vector3 W)
        {
            public static NormalCoefficients operator +(NormalCoefficients a,NormalCoefficients b)
                =>new(a.H+b.H,a.W+b.W);
        }
        private readonly record struct CanonicalNormalKey(Vector3 Anchor,float Height);
        private Dictionary<CanonicalNormalKey,NormalCoefficients>? _normalAuditBaseline;

        private static NormalCoefficients CanonicalCoefficients(Face face)
        {
            var b=face.TB-face.TA;var c=face.TC-face.TA;
            float bh=face.B.Y-face.A.Y,ch=face.C.Y-face.A.Y;
            return new(c*bh-b*ch,c.Cross(b));
        }

        internal void AuditCanonicalNormals(bool comparePrevious)
        {
            if(_source is null||_frame is null||_faces.Count==0)
                throw new InvalidOperationException("Missing canonical normal audit geometry.");
            var field=new Dictionary<CanonicalNormalKey,NormalCoefficients>();
            foreach(var face in _faces)
            {
                if(face.Wall)continue;
                var coefficients=CanonicalCoefficients(face);
                void Add(Vector3 anchor,float height)
                {
                    var key=new CanonicalNormalKey(anchor,height);
                    field[key]=field.GetValueOrDefault(key)+coefficients;
                }
                Add(face.TA,face.A.Y);Add(face.TB,face.B.Y);Add(face.TC,face.C.Y);
            }
            float tilePixels=Math.Max(2f,_meshScale*1.1f/_source.Physical.M);
            float factor=_meshScale/tilePixels/(_source.Physical.M/1.1f);
            var east=_meshNorth.Cross(_meshCenter).Normalized();
            var vertical=east.Cross(_meshNorth);
            int vertices=0,inclined=0,accepted=0,rejected=0,inclinedAccepted=0;
            float maxError=0f;
            foreach(var face in _faces)
            {
                var own=CanonicalCoefficients(face);
                void Check(Vector3 p,Vector3 anchor)
                {
                    var reference=(face.Wall?face.Normal:_normalScratch[p]).Normalized();
                    var coefficient=face.Wall?own:field[new(anchor,p.Y)];
                    var reconstructed=new Vector3(factor*coefficient.H.Dot(_meshNorth),
                        factor*factor*coefficient.W.Dot(vertical),factor*coefficient.H.Dot(east)).Normalized();
                    float error=reference.DistanceTo(reconstructed);
                    bool slope=Mathf.Abs(reference.X)>1e-4f||Mathf.Abs(reference.Z)>1e-4f;
                    vertices++;
                    if(slope)inclined++;
                    if(float.IsFinite(error)&&error<=.01f&&reference.LengthSquared()>.5f&&reconstructed.LengthSquared()>.5f)
                    {
                        accepted++;
                        if(slope)inclinedAccepted++;
                    }
                    else rejected++;
                    if(float.IsFinite(error))maxError=Math.Max(maxError,error);
                }
                Check(face.A,face.TA);Check(face.B,face.TB);Check(face.C,face.TC);
            }
            int common=0,stable=0;
            if(comparePrevious)
            {
                if(_normalAuditBaseline is null)throw new InvalidOperationException("Missing normal audit baseline.");
                foreach(var pair in field)
                    if(_normalAuditBaseline.TryGetValue(pair.Key,out var prior))
                    {
                        common++;
                        if(prior==pair.Value)stable++;
                    }
                _normalAuditBaseline=null;
                if(common==0)throw new InvalidOperationException("Normal audit did not exercise overlapping windows.");
            }
            else _normalAuditBaseline=field;
            if(accepted==0||accepted+rejected!=vertices)
                throw new InvalidOperationException("Canonical normal audit did not reconstruct any normals.");
            GD.Print(FormattableString.Invariant($"GA_PERF03E3B_NORMAL compare={comparePrevious} vertices={vertices} inclined={inclined} accepted={accepted} inclined_accepted={inclinedAccepted} rejected={rejected} common={common} stable={stable} max_error={maxError:F8}"));
        }
    }
}
