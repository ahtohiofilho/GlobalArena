using Godot;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private sealed partial class PlayerRelief
    {
        // Bake a small periodic atlas ONCE. No fragment sine/hash of a
        // large local coordinate, no texture re-generation while navigating.
        // The periodic lattice and mipmaps avoid abrupt wrap transitions.
        private static ImageTexture CreateGrainAtlas()
        {
            const int size=256;
            var pixels=new byte[size*size];
            static float Hash(int x,int y,int period,uint salt)
            {
                uint n=unchecked((uint)(x%period)*0x8da6b343U^(uint)(y%period)*0xd8163841U^salt);
                n=unchecked((n^(n>>16))*0x7feb352dU);
                n=unchecked((n^(n>>15))*0x846ca68bU);
                return ((n^(n>>16))&0xffffU)/65535f;
            }
            static float Noise(float x,float y,int period,uint salt)
            {
                int ix=(int)Mathf.Floor(x),iy=(int)Mathf.Floor(y);
                float u=x-ix,v=y-iy;
                u=u*u*(3f-2f*u);v=v*v*(3f-2f*v);
                return Mathf.Lerp(Mathf.Lerp(Hash(ix,iy,period,salt),Hash(ix+1,iy,period,salt),u),
                    Mathf.Lerp(Hash(ix,iy+1,period,salt),Hash(ix+1,iy+1,period,salt),u),v);
            }
            for(int y=0;y<size;y++)
                for(int x=0;x<size;x++)
                {
                    float u=(x+0.5f)/size,v=(y+0.5f)/size;
                    float broad=Noise(u*8f,v*8f,8,17U),fine=Noise(u*48f,v*48f,48,59U);
                    pixels[y*size+x]=(byte)Mathf.Clamp(Mathf.Round(255f*(0.67f*broad+0.33f*fine)),0f,255f);
                }
            var image=Image.CreateFromData(size,size,false,Image.Format.L8,pixels);
            if(image.GenerateMipmaps()!=Error.Ok)throw new InvalidOperationException("Could not mipmap relief texture.");
            return ImageTexture.CreateFromImage(image);
        }

        internal Dictionary<PhysicalTacticalTileId,Vector3[]> TextureAnchors()
            =>_faces.GroupBy(f=>f.Tile).ToDictionary(g=>g.Key,g=>g.SelectMany(f=>new[]{f.TA,f.TB,f.TC}).ToArray());

        internal void VerifyTextureAnchors(IReadOnlyDictionary<PhysicalTacticalTileId,Vector3[]> baseline)
        {
            var current=TextureAnchors();
            var common=current.Keys.Where(baseline.ContainsKey).ToArray();
            if(common.Length==0||common.Any(id=>!current[id].SequenceEqual(baseline[id])))
                throw new InvalidOperationException("Canonical terrain texture changed during navigation.");
        }
    }

    private async System.Threading.Tasks.Task VerifyReliefTextureNavigation(Func<string,System.Threading.Tasks.Task> capture)
    {
        var center=_navigation.Center(NorthAxis);float zoom=_tacticalZoom;
        var opening=_player.CaptureContinuation().OpeningHash;
        var baseline=_playerRelief!.TextureAnchors();
        // Exercise normal drag and wheel callbacks, not an alternate camera.
        var point=_canvas.Size*0.5f;
        var shift=new Vector2(36,22);
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=point});
        OnMapGuiInput(new InputEventMouseMotion{Position=point+shift,Relative=shift,ButtonMask=MouseButtonMask.Left});
        OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=point+shift});
        if(_navigation.Center(NorthAxis).DistanceSquaredTo(center)<1e-12f)
            throw new InvalidOperationException("Texture navigation smoke did not pan.");
        ReliefPresentation();_playerRelief.VerifyTextureAnchors(baseline);
        await capture("02b_relief_pan");
        OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.WheelUp,Position=point});
        if(_tacticalZoom==zoom)throw new InvalidOperationException("Texture navigation smoke did not zoom.");
        ReliefPresentation();_playerRelief.VerifyTextureAnchors(baseline);
        await capture("02c_relief_zoom");
        _navigation.SetCenter(center,NorthAxis);_tacticalZoom=zoom;RequestMapRedraw();
        ReliefPresentation();_playerRelief.VerifyTextureAnchors(baseline);
        if(_player.CaptureContinuation().OpeningHash!=opening)
            throw new InvalidOperationException("Texture navigation changed authority.");
        GD.Print("GA_SUEF_RELIEF_TEXTURE_PASS canonical=true pan=true zoom=true authority=true");
    }
}
