using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace GlobalArena.Godot;

/// <summary>
/// Permanent isolated visual review surface. Filters change visibility, not
/// generation: a roster shown here is exactly the roster the generator chose.
/// No world startup, kernel calls, frame polling, or changes to saved games.
/// </summary>
public partial class GaFlagLab : Control
{
    private const int BatchSize=4;
    private readonly GaFlagTextureCache cache=new();
    private readonly List<Card> cards=new();
    private LineEdit seedInput=null!,recipeFilter=null!;
    private OptionButton ownerFilter=null!,familyFilter=null!,rosterSize=null!;
    private Button apply=null!,next=null!,previous=null!;
    private Label status=null!,message=null!;
    private GridContainer grid=null!;
    private ScrollContainer scroll=null!;
    private ulong currentSeed;
    private int currentSize;
    private sealed record Card(ulong Seed,GaFlagDescriptor Flag,PanelContainer Panel,
        TextureRect Preview,TextureRect Thumbnail);

    public override void _Ready()
    {
        bool smoke=System.Environment.GetEnvironmentVariable("GA_CIV_FLAG_LAB_SMOKE")=="1";
        try
        {
            Theme=GaVisualFoundation.BuildTheme();
            BuildUi();
            string initial=smoke?"42":System.Environment.GetEnvironmentVariable("GA_CIV_FLAG_SEED")??"104729";
            seedInput.Text=initial;
            if(!ApplyInput()) { seedInput.Text="104729"; ApplyInput(); }
            if(smoke) _=RunSmoke();
        }
        catch(Exception ex)
        {
            GD.PushError("GA_CIV_FLAG05_LAB_FAIL "+ex);
            GetTree().Quit(1);
        }
    }

    private static Label TextLabel(string text,int size=16)
    {
        var label=new Label{Text=text};
        label.AddThemeFontSizeOverride("font_size",size);
        return label;
    }

    private static Button Action(string label,Action action)
    {
        var button=new Button{Text=label};
        button.Pressed+=()=>action();
        return button;
    }

    private static OptionButton Choice(IEnumerable<string> labels)
    {
        var choice=new OptionButton();
        foreach(var label in labels) choice.AddItem(label);
        choice.Select(0);
        return choice;
    }

    private static HBoxContainer Row(VBoxContainer parent)
    {
        var row=new HBoxContainer();
        row.AddThemeConstantOverride("separation",10);
        parent.AddChild(row);
        return row;
    }

    private void BuildUi()
    {
        var background=new ColorRect{Color=new Color("#171d25"),MouseFilter=MouseFilterEnum.Ignore};
        AddChild(background);
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var margin=new MarginContainer();
        AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach(string side in new[]{"left","right","top","bottom"})
            margin.AddThemeConstantOverride("margin_"+side,16);
        var root=new VBoxContainer();
        root.AddThemeConstantOverride("separation",8);
        margin.AddChild(root);
        root.AddChild(TextLabel("GLOBAL ARENA  /  FLAG LAB",26));
        root.AddChild(TextLabel("Four consecutive seeds | deterministic rosters | presentation only",15));

        var controls=Row(root);
        controls.AddChild(TextLabel("First seed"));
        seedInput=new LineEdit{CustomMinimumSize=new Vector2(216,0),MaxLength=20,
            PlaceholderText="Unsigned 64-bit seed"};
        controls.AddChild(seedInput);
        apply=Action("Generate",()=>ApplyInput()); controls.AddChild(apply);
        previous=Action("Previous 4",()=>Step(false)); controls.AddChild(previous);
        next=Action("Next 4",()=>Step(true)); controls.AddChild(next);
        controls.AddChild(TextLabel("Civilizations"));
        rosterSize=Choice(Enumerable.Range(2,6).Select(n=>n.ToString(CultureInfo.InvariantCulture)));
        rosterSize.Select(5);
        controls.AddChild(rosterSize);
        seedInput.TextSubmitted+=_=>ApplyInput();
        // The roster-size selection is staged until Generate is pressed.

        var filters=Row(root);
        filters.AddChild(TextLabel("Inspect"));
        ownerFilter=Choice(new[]{"All owners"}.Concat(Enumerable.Range(1,7).Select(n=>
            n+" / "+GaCivilizationVisualIdentity.EnglishNameFor((ulong)n))));
        filters.AddChild(ownerFilter);
        familyFilter=Choice(new[]{"All families"}.Concat(Enum.GetNames<GaFlagFamily>()));
        filters.AddChild(familyFilter);
        recipeFilter=new LineEdit{PlaceholderText="Recipe ID contains...",SizeFlagsHorizontal=SizeFlags.ExpandFill};
        filters.AddChild(recipeFilter);
        filters.AddChild(Action("Reset filters",()=>{
            ownerFilter.Select(0);familyFilter.Select(0);recipeFilter.Text="";ApplyFilters();
        }));
        ownerFilter.ItemSelected+=_=>ApplyFilters();
        familyFilter.ItemSelected+=_=>ApplyFilters();
        recipeFilter.TextChanged+=_=>ApplyFilters();
        status=TextLabel("",15);root.AddChild(status);
        message=TextLabel("",14);root.AddChild(message);

        scroll=new ScrollContainer{SizeFlagsVertical=SizeFlags.ExpandFill,
            SizeFlagsHorizontal=SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        root.AddChild(scroll);
        grid=new GridContainer{Columns=4,SizeFlagsHorizontal=SizeFlags.ExpandFill};
        grid.AddThemeConstantOverride("h_separation",10);
        grid.AddThemeConstantOverride("v_separation",10);
        scroll.AddChild(grid);
    }

    private bool ApplyInput()
    {
        if(!ulong.TryParse(seedInput.Text,NumberStyles.None,CultureInfo.InvariantCulture,out ulong seed))
        {
            message.Text="Invalid seed: enter an integer from 0 to 18446744073709551615.";
            return false;
        }
        int size=rosterSize.Selected+2;
        if(cards.Count!=0&&seed==currentSeed&&size==currentSize)
        {
            message.Text="Roster unchanged; textures reused.";
            ApplyFilters();
            return true;
        }
        Rebuild(seed,size);
        return true;
    }

    private void Step(bool forward)
    {
        ulong seed=unchecked(forward?currentSeed+(ulong)BatchSize:currentSeed-(ulong)BatchSize);
        seedInput.Text=seed.ToString(CultureInfo.InvariantCulture);
        // Navigation changes only the seed, not an uncommitted roster size.
        rosterSize.Select(currentSize-2);
        ApplyInput();
    }

    private static TextureRect Picture(ImageTexture texture,int width,int height)=>new()
    {
        Texture=texture,CustomMinimumSize=new Vector2(width,height),
        ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter=TextureFilterEnum.Linear,
        SizeFlagsHorizontal=SizeFlags.ShrinkCenter,MouseFilter=MouseFilterEnum.Ignore
    };

    private Card MakeCard(ulong seed,GaFlagDescriptor flag)
    {
        var texture=cache.Get(flag);
        var panel=new PanelContainer{CustomMinimumSize=new Vector2(216,0),
            SizeFlagsHorizontal=SizeFlags.ExpandFill};
        var style=new StyleBoxFlat{BgColor=new Color("#252e39"),
            BorderColor=new Color("#485565"),BorderWidthLeft=1,BorderWidthRight=1,
            BorderWidthTop=1,BorderWidthBottom=1,ContentMarginLeft=10,ContentMarginRight=10,
            ContentMarginTop=8,ContentMarginBottom=8};
        panel.AddThemeStyleboxOverride("panel",style);
        var body=new VBoxContainer();body.AddThemeConstantOverride("separation",5);
        panel.AddChild(body);
        body.AddChild(TextLabel("Seed "+seed.ToString(CultureInfo.InvariantCulture),13));
        var identity=new HBoxContainer();
        var swatch=new ColorRect{Color=GaCivilizationVisualIdentity.FlagColorFor(flag.Owner),
            CustomMinimumSize=new Vector2(16,16),SizeFlagsVertical=SizeFlags.ShrinkCenter};
        identity.AddChild(swatch);
        identity.AddChild(TextLabel("C"+flag.Owner+" / "+GaCivilizationVisualIdentity.EnglishNameFor(flag.Owner),15));
        body.AddChild(identity);
        var preview=Picture(texture,180,120);
        var thumbnail=Picture(texture,60,40);
        body.AddChild(preview);
        var mini=new HBoxContainer();
        mini.AddChild(thumbnail);mini.AddChild(TextLabel("60 x 40",13));
        body.AddChild(mini);
        var recipe=TextLabel(flag.Recipe.Id,13);
        recipe.ClipText=true;recipe.TooltipText=flag.Recipe.Id;
        body.AddChild(recipe);
        var inks=new HBoxContainer();
        foreach(int slot in Enumerable.Range(0,flag.Inks.Count))
            inks.AddChild(new ColorRect{Color=flag.ColorForSlot(slot),CustomMinimumSize=new Vector2(20,14)});
        inks.AddChild(TextLabel(flag.Inks.Count+" inks",12));
        body.AddChild(inks);
        return new Card(seed,flag,panel,preview,thumbnail);
    }

    private void Rebuild(ulong seed,int size)
    {
        // Build replacements before retiring the current view. Keep the
        // cache alive across batches so Previous / Next reuse resident textures.
        var replacement=new List<Card>();
        var owners=Enumerable.Range(1,size).Select(n=>(ulong)n).ToArray();
        for(int i=0;i<BatchSize;i++)
        {
            ulong s=unchecked(seed+(ulong)i);
            foreach(var flag in GaFlagGenerator.GenerateRoster(s,owners))
                replacement.Add(MakeCard(s,flag));
        }
        foreach(var card in cards)
        {
            grid.RemoveChild(card.Panel);
            card.Panel.QueueFree();
        }
        cards.Clear();
        cards.AddRange(replacement);
        foreach(var card in cards) grid.AddChild(card.Panel);
        currentSeed=seed;currentSize=size;
        scroll.ScrollVertical=0;
        message.Text="Four rosters generated. Seed navigation wraps at UInt64 limits.";
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        int owner=ownerFilter.Selected,family=familyFilter.Selected;
        string query=recipeFilter.Text.Trim();
        int shown=0;
        foreach(var card in cards)
        {
            bool match=(owner==0||card.Flag.Owner==(ulong)owner) &&
                (family==0||(int)card.Flag.Recipe.Family==family-1) &&
                card.Flag.Recipe.Id.Contains(query,StringComparison.OrdinalIgnoreCase);
            card.Panel.Visible=match;
            if(match) shown++;
        }
        status.Text=$"Showing {shown}/{cards.Count} flags   |   Resident textures {cache.Count}/64   |   Rasterizations {cache.RenderCount}";
    }

    private static void Require(bool value,string reason)
    {
        if(!value) throw new InvalidOperationException(reason);
    }

    private string[] Signatures()=>cards.Select(c=>c.Seed+":"+c.Flag.Owner+":"+c.Flag.Signature).ToArray();

    private async Task RunSmoke()
    {
        try
        {
            Require(cards.Count==28&&currentSeed==42&&currentSize==7,"Initial batch");
            var signatures=Signatures();
            var textures=cards.Select(c=>c.Preview.Texture).ToArray();
            Require(cards.All(c=>ReferenceEquals(c.Preview.Texture,c.Thumbnail.Texture)),"Thumbnail resource duplication");
            int renders=cache.RenderCount;
            ownerFilter.Select(3);ownerFilter.EmitSignal(OptionButton.SignalName.ItemSelected,3L);
            Require(cards.Count(c=>c.Panel.Visible)==4&&cache.RenderCount==renders,"Owner filtering changed generation");
            familyFilter.Select((int)cards[0].Flag.Recipe.Family+1);
            familyFilter.EmitSignal(OptionButton.SignalName.ItemSelected,(long)familyFilter.Selected);
            int expected=cards.Count(c=>c.Flag.Owner==3 && c.Flag.Recipe.Family==cards[0].Flag.Recipe.Family);
            Require(cards.Count(c=>c.Panel.Visible)==expected,"Family filter");
            recipeFilter.Text="NO_SUCH_RECIPE";
            recipeFilter.EmitSignal(LineEdit.SignalName.TextChanged,recipeFilter.Text);
            Require(cards.All(c=>!c.Panel.Visible)&&cache.RenderCount==renders,"Recipe filter");
            ownerFilter.Select(0);familyFilter.Select(0);recipeFilter.Text="";
            recipeFilter.EmitSignal(LineEdit.SignalName.TextChanged,"");
            Require(cards.All(c=>c.Panel.Visible),"Filter reset");
            apply.EmitSignal(Button.SignalName.Pressed);
            Require(Signatures().SequenceEqual(signatures)&&cache.RenderCount==renders,"Same batch regenerated");
            seedInput.Text="18446744073709551616";apply.EmitSignal(Button.SignalName.Pressed);
            Require(Signatures().SequenceEqual(signatures)&&cache.RenderCount==renders,"Invalid seed changed batch");
            next.EmitSignal(Button.SignalName.Pressed);
            Require(currentSeed==46&&cards.Count==28,"Next batch");
            int afterNext=cache.RenderCount;
            previous.EmitSignal(Button.SignalName.Pressed);
            Require(currentSeed==42&&Signatures().SequenceEqual(signatures)&&cache.RenderCount==afterNext,
                "Previous batch not deterministic or cached");
            Require(cards.Select((c,i)=>ReferenceEquals(c.Preview.Texture,textures[i])).All(v=>v),
                "Previous batch texture identity");
            rosterSize.Select(0);apply.EmitSignal(Button.SignalName.Pressed);
            Require(currentSize==2&&cards.Count==8,"Roster size");
            rosterSize.Select(5);apply.EmitSignal(Button.SignalName.Pressed);
            Require(currentSize==7&&Signatures().SequenceEqual(signatures),"Roster restoration");
            Require(cache.Count<=64,"Unbounded cache");
            for(int i=0;i<3;i++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            string? output=System.Environment.GetEnvironmentVariable("GA_CIV_FLAG_CAPTURE_DIR");
            if(!string.IsNullOrWhiteSpace(output))
            {
                System.IO.Directory.CreateDirectory(output);
                using var image=GetViewport().GetTexture().GetImage();
                Require(image.SavePng(System.IO.Path.Combine(output,"flag-lab.png"))==Error.Ok,"Lab capture");
            }
            GD.Print("GA_CIV_FLAG05_LAB_PASS batch=28 filters=true seed=true roster=true reuse=true thumbnails=true");
            GetTree().Quit(0);
        }
        catch(Exception ex)
        {
            GD.PushError("GA_CIV_FLAG05_LAB_FAIL "+ex);
            GetTree().Quit(1);
        }
    }
}
