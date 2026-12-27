using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Physical cartography is a presentation-only cube atlas. Bake the
    // disclosed G96 cell polygons once, then inverse-project one texture
    // per visible pixel. No fine-cell traversal during pan/zoom/bearing.
    // G12 still owns province hit tests, names and economic overlays.
    private sealed class StrategicPhysicalAtlas
    {
        internal const int Side=768,Width=Side*3,Height=Side*2;
        internal readonly SuefPlayerMap Source;
        internal readonly ImageTexture Texture;
        internal readonly byte[] Pixels=new byte[Width*Height*4];

        internal StrategicPhysicalAtlas(SuefLab lab,SuefPlayerMap source)
        {
            Source=source;
            var vertices=source.PhysicalVertices.ToDictionary(v=>v.Id,v=>V(v.Position));
            var polygon=new Vector3[16];
            var first=new Vector3[16];var second=new Vector3[16];
            var projected=new Vector2[16];
            foreach(var tile in source.Tiles)
            {
                int count=tile.Boundary.Count;
                for(int i=0;i<count;i++)polygon[i]=vertices[tile.Boundary[i]];
                var tint=lab.DisplayTileColor(tile);
                for(int face=0;face<6;face++)
                {
                    for(int i=0;i<count;i++)first[i]=FaceCoordinates(polygon[i],face);
                    var a=first;var b=second;int n=count;
                    // Gnomonic cube face: z >= |x| and z >= |y|.
                    // Clip in homogeneous 3D before perspective division,
                    // including cells that cross cube edges or corners.
                    for(int plane=0;plane<4&&n>=3;plane++)
                    {
                        n=Clip(a,n,b,plane);
                        (a,b)=(b,a);
                    }
                    if(n<3)continue;
                    for(int i=0;i<n;i++)
                        projected[i]=new Vector2(a[i].X/a[i].Z+1f,a[i].Y/a[i].Z+1f)*(Side*.5f);
                    Paint(face,projected,n,tint);
                }
            }
            using var image=Image.CreateFromData(Width,Height,false,Image.Format.Rgba8,Pixels);
            Texture=ImageTexture.CreateFromImage(image);
        }

        private static Vector3 FaceCoordinates(Vector3 p,int face)=>face switch
        {
            0=>new(p.Z,p.Y,p.X),1=>new(-p.Z,p.Y,-p.X),
            2=>new(p.X,p.Z,p.Y),3=>new(p.X,-p.Z,-p.Y),
            4=>new(-p.X,p.Y,p.Z),_=>new(p.X,p.Y,-p.Z)
        };

        private static int FaceFor(Vector3 p)
        {
            var a=p.Abs();
            if(a.X>=a.Y&&a.X>=a.Z)return p.X>=0f?0:1;
            if(a.Y>=a.Z)return p.Y>=0f?2:3;
            return p.Z>=0f?4:5;
        }

        private static float Plane(Vector3 p,int plane)=>plane switch
        {
            0=>p.Z-p.X,1=>p.Z+p.X,2=>p.Z-p.Y,_=>p.Z+p.Y
        };

        private static int Clip(Vector3[] input,int count,Vector3[] output,int plane)
        {
            int n=0;
            var a=input[count-1];float da=Plane(a,plane);
            for(int i=0;i<count;i++)
            {
                var b=input[i];float db=Plane(b,plane);
                if((da>=0f)!=(db>=0f))output[n++]=a.Lerp(b,da/(da-db));
                if(db>=0f)output[n++]=b;
                a=b;da=db;
            }
            return n;
        }

        private static byte Channel(float c)=>(byte)Mathf.RoundToInt(Mathf.Clamp(c,0f,1f)*255f);
        private void Paint(int face,Vector2[] p,int count,Color tint)
        {
            float ymin=p[0].Y,ymax=ymin;
            for(int i=1;i<count;i++){ymin=Mathf.Min(ymin,p[i].Y);ymax=Mathf.Max(ymax,p[i].Y);}
            int y0=Math.Max(0,Mathf.CeilToInt(ymin-.5f)),y1=Math.Min(Side-1,Mathf.FloorToInt(ymax-.5f));
            byte red=Channel(tint.R),green=Channel(tint.G),blue=Channel(tint.B);
            int ox=(face%3)*Side,oy=(face/3)*Side;
            for(int y=y0;y<=y1;y++)
            {
                float scan=y+.5f,left=float.PositiveInfinity,right=float.NegativeInfinity;
                var a=p[count-1];
                for(int i=0;i<count;i++)
                {
                    var b=p[i];
                    if((a.Y<=scan&&b.Y>scan)||(b.Y<=scan&&a.Y>scan))
                    {
                        float x=a.X+(b.X-a.X)*(scan-a.Y)/(b.Y-a.Y);
                        left=Mathf.Min(left,x);right=Mathf.Max(right,x);
                    }
                    a=b;
                }
                if(left>right)continue;
                int x0=Math.Max(0,Mathf.CeilToInt(left-.5f)),x1=Math.Min(Side-1,Mathf.FloorToInt(right-.5f));
                for(int x=x0;x<=x1;x++)
                {
                    int at=((oy+y)*Width+ox+x)*4;
                    Pixels[at]=red;Pixels[at+1]=green;Pixels[at+2]=blue;Pixels[at+3]=255;
                }
            }
        }

        internal bool HasColor(Vector3 direction,Color tint)
        {
            int face=FaceFor(direction);var p=FaceCoordinates(direction,face);
            int x=Math.Clamp((int)((p.X/p.Z+1f)*Side*.5f),0,Side-1);
            int y=Math.Clamp((int)((p.Y/p.Z+1f)*Side*.5f),0,Side-1);
            int at=(((face/3)*Side+y)*Width+(face%3)*Side+x)*4;
            return Pixels[at+3]==255&&Pixels[at]==Channel(tint.R)&&
                Pixels[at+1]==Channel(tint.G)&&Pixels[at+2]==Channel(tint.B);
        }
    }

    private StrategicPhysicalAtlas? _strategicPhysical;
    private TextureRect? _strategicPhysicalControl;
    private ShaderMaterial? _strategicPhysicalMaterial;

    private StrategicPhysicalAtlas StrategicPhysical(SuefPlayerMap source)
    {
        if(_strategicPhysical is null||!ReferenceEquals(_strategicPhysical.Source,source))
            _strategicPhysical=new(this,source);
        return _strategicPhysical;
    }

    private void HideStrategicPhysical()
    {
        if(_strategicPhysicalControl is not null)_strategicPhysicalControl.Visible=false;
    }

    private void ShowStrategicPhysical(StrategicView view)
    {
        var atlas=StrategicPhysical(view.Source.Source);
        if(_strategicPhysicalControl is null)
        {
            var shader=new Shader{Code=@"
shader_type canvas_item;
render_mode unshaded;
uniform vec3 axis_center;
uniform vec3 axis_right;
uniform vec3 axis_up;
uniform vec2 screen_ratio;
uniform vec4 outside_color : source_color;
uniform vec4 unknown_color : source_color;
void fragment(){
    vec2 p=(UV-vec2(0.5))*screen_ratio;
    float r2=dot(p,p);
    if(r2>=1.0){COLOR=outside_color;}
    else{
        vec3 d=axis_center*sqrt(max(0.0,1.0-r2))+axis_right*p.x-axis_up*p.y;
        vec3 a=abs(d),q;
        int face;
        if(a.x>=a.y && a.x>=a.z){
            if(d.x>=0.0){face=0;q=vec3(d.z,d.y,d.x);}
            else{face=1;q=vec3(-d.z,d.y,-d.x);}
        }else if(a.y>=a.z){
            if(d.y>=0.0){face=2;q=vec3(d.x,d.z,d.y);}
            else{face=3;q=vec3(d.x,-d.z,-d.y);}
        }else{
            if(d.z>=0.0){face=4;q=vec3(-d.x,d.y,d.z);}
            else{face=5;q=vec3(d.x,d.y,-d.z);}
        }
        vec2 pixel=clamp(floor((q.xy/q.z+vec2(1.0))*384.0),vec2(0.0),vec2(767.0));
        vec2 offset=vec2(float(face%3),float(face/3))*768.0;
        vec4 sample_color=texture(TEXTURE,(offset+pixel+vec2(0.5))/vec2(2304.0,1536.0));
        COLOR=mix(unknown_color,vec4(sample_color.rgb,1.0),sample_color.a);
    }
}"};
            _strategicPhysicalMaterial=new ShaderMaterial{Shader=shader};
            _strategicPhysicalControl=new TextureRect{
                Name="StrategicPhysicalAtlas",ShowBehindParent=true,MouseFilter=Control.MouseFilterEnum.Ignore,
                ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.Scale,
                TextureFilter=CanvasItem.TextureFilterEnum.Nearest,Material=_strategicPhysicalMaterial};
            _canvas.AddChild(_strategicPhysicalControl);
            _strategicPhysicalControl.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        var control=_strategicPhysicalControl;
        if(control.Texture!=atlas.Texture)control.Texture=atlas.Texture;
        var material=_strategicPhysicalMaterial!;
        var center=_navigation.Center(NorthAxis);var up=ViewNorth(_navigation);
        material.SetShaderParameter("axis_center",center);
        material.SetShaderParameter("axis_right",up.Cross(center).Normalized());
        material.SetShaderParameter("axis_up",up);
        material.SetShaderParameter("screen_ratio",_canvas.Size/view.Scale);
        material.SetShaderParameter("outside_color",GaGraphiteTokens.Base);
        material.SetShaderParameter("unknown_color",GaGraphiteTokens.Recess);
        control.Visible=true;
    }

    private void VerifyStrategicPhysical(StrategicRows source)
    {
        var atlas=StrategicPhysical(source.Source);
        int count=0,minorityLand=0;
        var provinces=source.Rows.ToDictionary(r=>r.Region.Id);
        foreach(var tile in source.Source.Tiles)
        {
            if(!atlas.HasColor(V(tile.Center),DisplayTileColor(tile)))
                throw new InvalidOperationException($"Physical atlas missed disclosed tile center {tile.State.Tile.FineStrategicCellId.Value}.");
            count++;
            var row=provinces[source.Membership[tile.State.Tile]];
            if(row.Land<=row.Water&&SuefTerrainClassifier.Surface(tile.State.Terrain)==FoundationFineSurfaceKind.Land)
                minorityLand++;
        }
        if(!ReferenceEquals(atlas,StrategicPhysical(source.Source)))
            throw new InvalidOperationException("Physical atlas not reused.");
        GD.Print($"GA_WORLDGEN21F_ATLAS review={source.Source.GeographyReview} centers={count} minority_land={minorityLand} side={StrategicPhysicalAtlas.Side} cached=true");
    }
}
