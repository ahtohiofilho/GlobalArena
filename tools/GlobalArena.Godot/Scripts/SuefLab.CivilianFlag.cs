using System;
using System.Linq;
using Godot;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Owned by this scene, not by the world or a static global cache.
    // Only the player's own flag is exposed in the current HUD. Do not
    // publish hidden civilization locations or intelligence in this layer.
    private GaFlagTextureCache? _civilianFlagCache;
    private GaFlagDescriptor? _civilianFlag;
    private ImageTexture? _civilianFlagTexture;
    private TextureRect? _civilianFlagView;

    internal static bool SupportsFlagRoster(ulong[] owners)
    {
        int registered=GaCivilizationVisualIdentity.FlagPalette.Count-2;
        return owners.Length>0 && owners.Distinct().Count()==owners.Length &&
            owners.All(owner=>owner>=1UL && owner<=(ulong)registered);
    }

    private void PrepareCivilianFlag(ulong seed,ulong[] owners)
    {
        // Manual Lab allows up to 24 civilizations; the current palette
        // registers seven. Do not truncate a roster or invent colors.
        // Leave larger experimental matches usable with their old HUD.
        if(!SupportsFlagRoster(owners))
        {
            GD.Print($"GA_CIV_FLAG07_UNAVAILABLE roster={owners.Length} reason=unregistered_identity");
            return;
        }

        ulong owner=_civilian.Owner.Value;
        var opening=_recomposedSmoke?_civilian.Read().OpeningHash:default;
        var flags=GaFlagGenerator.GenerateRoster(seed,owners);
        _civilianFlag=flags.Single(flag=>flag.Owner==owner);
        _civilianFlagCache=new GaFlagTextureCache();
        _civilianFlagTexture=_civilianFlagCache.Get(_civilianFlag);
        if(_recomposedSmoke && _civilian.Read().OpeningHash!=opening)
            throw new InvalidOperationException("Flag preparation changed accepted world state.");
        GD.Print($"GA_CIV_FLAG07_READY owner={owner} seed={seed} roster={owners.Length} signature={_civilianFlag.Signature} textures=1");
    }

    private void AttachCivilianFlag(HBoxContainer top)
    {
        if(_civilianFlagTexture is null)return;
        _civilianFlagView=new TextureRect
        {
            Name="CivilizationFlag",
            Texture=_civilianFlagTexture,
            CustomMinimumSize=new Vector2(54,36),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter=TextureFilterEnum.Linear,
            SizeFlagsHorizontal=SizeFlags.ShrinkCenter,
            SizeFlagsVertical=SizeFlags.ShrinkCenter,
            MouseFilter=MouseFilterEnum.Ignore
        };
        top.AddChild(_civilianFlagView);
    }

    private void VerifyCivilianFlagHud()
    {
        if(_civilianFlag is null)
        {
            if(_civilianFlagView is not null || _civilianFlagTexture is not null ||
                _civilianFlagCache is not null)
                throw new InvalidOperationException("Unsupported roster created a partial flag.");
            return;
        }

        if(_civilianFlagView is null || _civilianFlagTexture is null || _civilianFlagCache is null ||
            !_civilianFlagView.IsVisibleInTree() || _civilianFlagView.GetParent() is not HBoxContainer ||
            _civilianFlagView.MouseFilter!=MouseFilterEnum.Ignore ||
            !ReferenceEquals(_civilianFlagView.Texture,_civilianFlagTexture) ||
            _civilianFlag.Owner!=_civilian.Owner.Value ||
            !GaFlagGenerator.Qualifies(_civilianFlag.Recipe,_civilianFlag.Inks,_civilianFlag.Owner) ||
            _civilianFlagCache.Count!=1 || _civilianFlagCache.RenderCount!=1 ||
            _civilianFlagTexture.GetWidth()!=180 || _civilianFlagTexture.GetHeight()!=120 ||
            _civilianFlagView.Size.X<54 || _civilianFlagView.Size.Y<36 ||
            _canvas.Size!=((Control)_canvas.GetParent()).Size)
            throw new InvalidOperationException("Civilization flag lost its HUD or one-time texture contract.");
    }
}
