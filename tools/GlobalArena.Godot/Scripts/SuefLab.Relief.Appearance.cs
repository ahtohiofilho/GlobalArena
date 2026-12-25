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

        // Legacy fallback when continuous disclosed fields are absent.
        // The continuous palette adds an absolute-altitude material accent
        // without reclassifying climate or changing the physical surface.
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
            return ClimateTint(cover,tile.State.Terrain==SuefTerrainKind.Wetland,tile.RelativeElevationRaw);
        }
        private static Color ClimateTint(SuefLandCoverReading cover,bool wetland,long? elevationRaw=null)
        {
            // Same agricultural moisture curve on both sides of its
            // maximum, with different dry/wet identities. Full productive
            // plateau stays green rather than shading into a forest.
            float p=cover.AgriculturalReferenceMicro/1_000_000f;
            var sand=new Color("#d3b77d");
            var semi=new Color("#b19a70");
            var fields=new Color("#89b45e");
            var forest=new Color("#416744");
            static float Blend(float value,float lo,float hi)
            {
                float t=Mathf.Clamp((value-lo)/(hi-lo),0f,1f);
                return t*t*(3f-2f*t);
            }
            const float desertLimit=SuefLandCoverReading.DesertYieldCeiling/1_000_000f;
            const float fieldsLimit=SuefLandCoverReading.FieldsYieldFloor/1_000_000f;
            const float semiAnchor=(desertLimit+fieldsLimit)*0.5f;
            const float fullForestYield=0.75f;
            var soil=cover.VisualBand switch
            {
                SuefAgriculturalVisualBand.Desert=>sand,
                SuefAgriculturalVisualBand.SemiArid=>p<=semiAnchor
                    ?sand.Lerp(semi,Blend(p,desertLimit,semiAnchor))
                    :semi.Lerp(fields,Blend(p,semiAnchor,fieldsLimit)),
                SuefAgriculturalVisualBand.Fields=>fields,
                SuefAgriculturalVisualBand.Forest=>fields.Lerp(forest,Blend(fieldsLimit-p,0f,fieldsLimit-fullForestYield)),
                _=>throw new ArgumentOutOfRangeException(nameof(cover))
            };
            // Actual natural best-crop yield colors the soil. Moisture still
            // controls the independent forest accent and tree placement.
            // Keep old anchor colors and transitions, no per-world quantiles.
            if(cover.NaturalCropFractionMicro is not null)
            {
                float fertility=cover.GroundFertilityMicro/1_000_000f;
                soil=fertility<=semiAnchor
                    ?sand.Lerp(semi,Blend(fertility,desertLimit,semiAnchor))
                    :semi.Lerp(fields,Blend(fertility,semiAnchor,fieldsLimit));
                float humid=Blend(cover.MoistureRaw,766_667f,900_000f);
                soil=soil.Lerp(forest,humid);
            }
            // Preserve the special retained-wetland material and its
            // existing canopy shading, rather than recolor it as desert.
            if(wetland)
            {
                float canopy=cover.CanopyMicro/1_000_000f;
                soil=new Color("#687f72").Lerp(new Color("#506e4d"),canopy*canopy);
            }
            // Muted mineral brown-grey, progressively stronger only on
            // elevated land. The original biome remains in the mixture.
            // Snow is applied last, so fully frozen land stays unchanged.
            soil=soil.Lerp(new Color("#76655d"),SuefHighlandPresentation.TintWeight(elevationRaw));
            return soil.Lerp(new Color("#cbd1cd"),cover.SnowMicro/1_000_000f);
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
            bool Near(Color a,Color b)=>Mathf.Abs(a.R-b.R)<0.00001f&&Mathf.Abs(a.G-b.G)<0.00001f&&Mathf.Abs(a.B-b.B)<0.00001f;
            Color Warm(long m)=>ClimateTint(SuefLandCoverReading.FromClimate(m,0),false);
            var sand=new Color("#d3b77d");
            var semi=Warm(425_000); // 65% reference yield
            var fields=Warm(650_000);
            var forest=Warm(900_000);
            foreach(long moisture in new long[]{0,30_000,100_000,180_000,200_000,300_000,304_762})
                if(!Near(Warm(moisture),sand))
                    throw new InvalidOperationException("Desert band must have a single sand identity.");
            if(!Near(semi,new Color("#b19a70"))||!Near(fields,new Color("#89b45e"))||
                !Near(forest,new Color("#416744"))||!Near(Warm(1_000_000),forest)||
                !Near(Warm(600_000),fields)||!Near(Warm(750_000),fields)||
                sand.R<=sand.G||sand.G<=sand.B||semi.R<=semi.G||
                fields.G<=fields.R||forest.G>=fields.G)
                throw new InvalidOperationException("Expected four distinct agricultural soil anchors.");
            foreach(long boundary in new long[]{304_762,425_000,566_667,650_000,766_667,900_000})
                if(!Near(Warm(boundary-1),Warm(boundary+1)))
                    throw new InvalidOperationException("Ground tint must remain continuous across visual bands.");
            if(SuefLandCoverReading.FromClimate(100_000,0).RepresentativeTrees!=0||
                SuefLandCoverReading.FromClimate(400_000,0).RepresentativeTrees!=1||
                SuefLandCoverReading.FromClimate(650_000,0).RepresentativeTrees!=1||
                SuefLandCoverReading.FromClimate(900_000,0).RepresentativeTrees!=3||
                SuefLandCoverReading.FromClimate(900_000,-700_000).RepresentativeTrees!=0)
                throw new InvalidOperationException("Vegetation must follow agricultural bands and snow.");
            if(!Near(ClimateTint(new SuefLandCoverReading(100_000,0,0),true),new Color("#687f72"))||
                !Near(ClimateTint(new SuefLandCoverReading(750_000,0,1_000_000),false),new Color("#cbd1cd"))||
                !Near(ClimateTint(new SuefLandCoverReading(100_000,0,1_000_000),false),new Color("#cbd1cd")))
                throw new InvalidOperationException("Wetland and snow material overrides must be preserved.");
            // Same moisture and trees, distinct economic fertility. The
            // actual founder-8 witness is dry, flat, fertile barley land.
            var dryClimate=SuefLandCoverReading.FromClimate(275_793,-494_671);
            var productive=dryClimate.WithNaturalCrop(1_458_937,1_562_500);
            var infertile=dryClimate.WithNaturalCrop(200_000,1_562_500);
            if(!Near(ClimateTint(productive,false,313_421),fields)||
                !Near(ClimateTint(infertile,false,313_421),sand)||
                productive.RepresentativeTrees!=dryClimate.RepresentativeTrees||
                !Near(ClimateTint(SuefLandCoverReading.FromClimate(900_000,0).WithNaturalCrop(1_500_000,1_562_500),false),forest)||
                !Near(ClimateTint(SuefLandCoverReading.FromClimate(900_000,-700_000).WithNaturalCrop(0,1_562_500),false),new Color("#cbd1cd")))
                throw new InvalidOperationException("Bound fertility tint must distinguish productive dry land and preserve vegetation/snow.");
            var mineral=new Color("#76655d");
            var highlandColors=new List<Color>();
            foreach(long moisture in new long[]{100_000,425_000,650_000,900_000})
            {
                var cover=SuefLandCoverReading.FromClimate(moisture,0);
                var low=ClimateTint(cover,false,500_000);
                var mid=ClimateTint(cover,false,1_150_000);
                var lower=ClimateTint(cover,false,900_000);
                var high=ClimateTint(cover,false,1_800_000);
                if(!Near(low,Warm(moisture))||!Near(mid,low.Lerp(mineral,0.35f))||
                    !Near(lower,low.Lerp(mineral,SuefHighlandPresentation.TintWeight(900_000)))||Near(lower,mid)||
                    !Near(high,low.Lerp(mineral,0.70f))||Near(low,high)||Near(high,mineral)||
                    !Near(high,ClimateTint(cover,false,2_000_000)))
                    throw new InvalidOperationException("Highland accent must be progressive, bounded and retain the soil identity.");
                highlandColors.Add(high);
            }
            if(highlandColors.Distinct().Count()!=4||
                !Near(ClimateTint(new SuefLandCoverReading(750_000,0,1_000_000),false,2_000_000),new Color("#cbd1cd")))
                throw new InvalidOperationException("Highland accent must preserve biome distinction and snow.");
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
