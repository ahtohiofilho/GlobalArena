using Godot;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private void CycleReliefAmplitude()
    {
        if(!ReliefActive)return;
        EnsurePlayerRelief();
        if(DisplayMap.CalibratedRelief)
        {
            _status.Text="Calibrated physical relief: 1.0x (kernel height).";
            return;
        }
        _playerRelief!.CycleAmplitude();
        RequestMapRedraw();
        _status.Text=$"Relief height {_playerRelief.ReliefAmplitude:F1}x (H). Presentation only.";
    }

    private void ToggleReliefPalette()
    {
        if(!ReliefActive)return;
        EnsurePlayerRelief();
        _playerRelief!.TogglePalette();
        RequestMapRedraw();
        _status.Text=_playerRelief.EnvironmentalPalette?"Environmental palette (P compares).":"Original altitude-coded palette (P compares).";
    }

    private sealed partial class PlayerRelief
    {
        // Provisional comparison, not a worldgen or physical slope parameter.
        private static readonly float[] Amplitudes={1.0f,1.2f,1.8f};
        private int _amplitudeIndex;
        internal float ReliefAmplitude=>Amplitudes[_amplitudeIndex];
        internal bool EnvironmentalPalette{get;private set;}=true;

        internal void CycleAmplitude()
        {
            _amplitudeIndex=(_amplitudeIndex+1)%Amplitudes.Length;
            _frame=null;
        }

        internal void TogglePalette()
        {
            EnvironmentalPalette=!EnvironmentalPalette;
            _frame=null;
        }

        // Keep elevation in the geometry; material colors indicate the
        // existing disclosed surface/vegetation category, not a height band.
        // No extra inference about moisture from undisclosed raw fields.
        private static Color EnvironmentalTint(SuefTerrainKind terrain)=>new(terrain switch
        {
            SuefTerrainKind.AridPlain or SuefTerrainKind.AridHill or SuefTerrainKind.AridHighland=>"#a48e6c",
            SuefTerrainKind.GrasslandPlain or SuefTerrainKind.GrasslandHill or SuefTerrainKind.VegetatedHighland=>"#788961",
            SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill=>"#506e4d",
            SuefTerrainKind.FrozenPlain or SuefTerrainKind.FrozenHill or SuefTerrainKind.FrozenHighland or SuefTerrainKind.FrozenMountain=>"#cbd1cd",
            SuefTerrainKind.RockyMountain=>"#827c74",
            SuefTerrainKind.Wetland=>"#687f72",
            SuefTerrainKind.OpenWater=>"#487ca7",
            SuefTerrainKind.FrozenWater=>"#badfeb",
            _=>"#899199"
        });
        internal static Color ContinuousLandTint(SuefMapTile tile)
        {
            if(tile.LandCover is not { } cover)return EnvironmentalTint(tile.State.Terrain);
            return ClimateTint(cover,tile.State.Terrain==SuefTerrainKind.Wetland);
        }
        private static Color ClimateTint(SuefLandCoverReading cover,bool wetland)
        {
            // Separate soil/grass moisture from visual canopy shadow.
            // Continuous interpolation through dry, semi-arid and green
            // anchors. In the snow-free reference climate the semi-arid
            // and green anchors correspond to the centers of the second
            // and third wood-potential quartiles. No new terrain classes.
            float moisture=cover.MoistureRaw/1_000_000f;
            var sand=new Color("#cdb27b");
            var dry=new Color("#a48e6c");
            var semi=new Color("#9b946f");
            var green=new Color("#7c9266");
            const float sandAnchor=0.03f,dryAnchor=0.18f,semiAnchor=0.34375f,greenAnchor=0.50625f;
            var soil=moisture<=dryAnchor
                ?sand.Lerp(dry,Mathf.Clamp((moisture-sandAnchor)/(dryAnchor-sandAnchor),0f,1f))
                :moisture<=semiAnchor
                ?dry.Lerp(semi,Mathf.Clamp((moisture-dryAnchor)/(semiAnchor-dryAnchor),0f,1f))
                :semi.Lerp(green,Mathf.Clamp((moisture-semiAnchor)/(greenAnchor-semiAnchor),0f,1f));
            if(wetland)soil=new Color("#687f72");
            float canopy=cover.CanopyMicro/1_000_000f;
            return soil.Lerp(new Color("#506e4d"),canopy*canopy)
                .Lerp(new Color("#cbd1cd"),cover.SnowMicro/1_000_000f);
        }
        private Color ReliefTileColor(SuefMapTile tile)
        {
            var state=tile.State;
            if(!EnvironmentalPalette)return Visible(state)?Terrain(state.Terrain):TileColor(state);
            var color=ContinuousLandTint(tile);
            return Visible(state)?color:color.Darkened(0.45f);
        }

        internal (Vector3 Position,Color Tint)[] AppearanceVertices()
            =>_faces.SelectMany(f=>new[]{(f.A,f.CA),(f.B,f.CB),(f.C,f.CC)}).ToArray();

        internal void VerifyEnvironmentalPalette()
        {
            var sand=ClimateTint(new SuefLandCoverReading(30_000,0,0),false);
            var dry=ClimateTint(new SuefLandCoverReading(180_000,123_076,0),false);
            if(sand.R<=dry.R||sand.G<=dry.G||sand.R<=sand.G||sand.G<=sand.B)
                throw new InvalidOperationException("Very dry soil should have a distinct warm sand tint.");
            var semiCover=new SuefLandCoverReading(343_750,375_000,0);
            var greenCover=new SuefLandCoverReading(506_250,625_000,0);
            var semi=ClimateTint(semiCover,false);
            var green=ClimateTint(greenCover,false);
            if(semiCover.RepresentativeTrees!=1||greenCover.RepresentativeTrees!=1||semi==green)
                throw new InvalidOperationException("Sparse semi-arid and fertile-looking land need distinct ground tint.");
            var forest=ClimateTint(new SuefLandCoverReading(750_000,1_000_000,0),false);
            bool Near(Color a,Color b)=>Mathf.Abs(a.R-b.R)<0.00001f&&Mathf.Abs(a.G-b.G)<0.00001f&&Mathf.Abs(a.B-b.B)<0.00001f;
            if(dry.R<=dry.G||semi==dry||green.G<=green.R||forest.G>=green.G||
                !Near(forest,new Color("#506e4d"))||!Near(ClimateTint(new SuefLandCoverReading(750_000,0,1_000_000),false),new Color("#cbd1cd")))
                throw new InvalidOperationException("Climate palette must progress from dry soil to green grass and canopy shade.");
            if(EnvironmentalTint(SuefTerrainKind.AridPlain)!=EnvironmentalTint(SuefTerrainKind.AridHill)||
                EnvironmentalTint(SuefTerrainKind.AridHill)!=EnvironmentalTint(SuefTerrainKind.AridHighland)||
                EnvironmentalTint(SuefTerrainKind.ForestPlain)!=EnvironmentalTint(SuefTerrainKind.ForestHill)||
                EnvironmentalTint(SuefTerrainKind.GrasslandPlain)!=EnvironmentalTint(SuefTerrainKind.GrasslandHill)||
                EnvironmentalTint(SuefTerrainKind.FrozenPlain)!=EnvironmentalTint(SuefTerrainKind.FrozenMountain)||
                EnvironmentalTint(SuefTerrainKind.AridPlain)==EnvironmentalTint(SuefTerrainKind.ForestPlain)||
                EnvironmentalTint(SuefTerrainKind.OpenWater)==EnvironmentalTint(SuefTerrainKind.AridPlain))
                throw new InvalidOperationException("Environmental palette should distinguish surfaces, not height bands.");
        }
    }

    private async System.Threading.Tasks.Task VerifyReliefAppearance(Func<string,System.Threading.Tasks.Task> capture)
    {
        var relief=_playerRelief!;
        var opening=_player.CaptureContinuation().OpeningHash;
        var baseline=relief.AppearanceVertices();
        var anchors=relief.TextureAnchors();
        relief.VerifyEnvironmentalPalette();
        if(relief.ReliefAmplitude!=1.0f||!relief.EnvironmentalPalette||baseline.Length==0||!baseline.Any(v=>v.Position.Y>0))
            throw new InvalidOperationException("Missing default appearance control.");
        void Compare(float factor,bool colors)
        {
            ReliefPresentation();
            relief.VerifyTextureAnchors(anchors);
            var current=relief.AppearanceVertices();
            if(current.Length!=baseline.Length)throw new InvalidOperationException("Appearance changed face count.");
            for(int i=0;i<current.Length;i++)
            {
                var a=baseline[i];var b=current[i];
                if(Mathf.Abs(a.Position.X-b.Position.X)>0.00001f||
                    Mathf.Abs(a.Position.Z-b.Position.Z)>0.00001f||
                    Mathf.Abs(a.Position.Y*factor-b.Position.Y)>0.00001f||
                    (colors&&a.Tint!=b.Tint))
                    throw new InvalidOperationException("Appearance changed canonical footprint or unexpected geometry/material.");
            }
            var probe=relief.Probe();
            if(relief.Pick(probe.Point)!=probe.Tile)throw new InvalidOperationException("Appearance changed picking contract.");
        }
        await capture("02e_relief_height10");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.H});
        if(relief.ReliefAmplitude!=1.2f)throw new InvalidOperationException("Height comparison failed.");
        Compare(1.2f,true);await capture("02d_relief_height12");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.H});
        if(relief.ReliefAmplitude!=1.8f)throw new InvalidOperationException("Height comparison failed.");
        Compare(1.8f,true);await capture("02f_relief_height18");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.H});Compare(1f,true);
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.P});
        if(relief.EnvironmentalPalette)throw new InvalidOperationException("Palette comparison failed.");
        Compare(1f,false);await capture("02g_relief_legacy_palette");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.P});
        if(!relief.EnvironmentalPalette)throw new InvalidOperationException("Environmental palette not restored.");
        Compare(1f,true);
        if(_player.CaptureContinuation().OpeningHash!=opening)
            throw new InvalidOperationException("Appearance changed authority.");
        GD.Print("GA_SUEF_RELIEF_APPEARANCE_PASS height=true palette=true anchors=true authority=true");
    }
}
