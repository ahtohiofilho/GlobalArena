using System;
using System.Collections.Generic;
using Godot;

namespace GlobalArena.Godot;

/// <summary>Rasterizes an immutable flag descriptor once, independently of
/// terrain, gameplay state and frame rendering. A single canonical resolution
/// serves both full previews and small UI slots.</summary>
internal static class GaFlagRenderer
{
    internal const int Width=180, Height=120;
    internal const int Version=1;
    private const int Subsamples=2;

    internal static void Validate(GaFlagDescriptor flag)
    {
        if(!GaFlagGenerator.Qualifies(flag.Recipe,flag.Inks,flag.Owner))
            throw new ArgumentException("Flag descriptor is not qualified.",nameof(flag));
    }

    private static byte Channel(float v)=>(byte)Math.Clamp((int)Math.Round(v*255.0),0,255);

    internal static Image Render(GaFlagDescriptor flag)
    {
        Validate(flag);
        var inks=new (int R,int G,int B)[flag.Inks.Count];
        for(int i=0;i<inks.Length;i++)
        {
            Color c=flag.ColorForSlot(i);
            inks[i]=(Channel(c.R),Channel(c.G),Channel(c.B));
        }

        // Fixed 2x2 subpixel samples smooth geometry edges while keeping
        // the interior colors exactly equal to the canonical flag inks.
        // No screen reads, shaders, font dependencies or per-frame work.
        var pixels=new byte[Width*Height*3];
        int count=Subsamples*Subsamples;
        for(int y=0;y<Height;y++)
            for(int x=0;x<Width;x++)
            {
                int r=0,g=0,b=0;
                for(int sy=0;sy<Subsamples;sy++)
                    for(int sx=0;sx<Subsamples;sx++)
                    {
                        double px=(x+(sx+.5)/Subsamples)*GaFlagCatalog.Width/Width;
                        double py=(y+(sy+.5)/Subsamples)*GaFlagCatalog.Height/Height;
                        int slot=flag.Recipe.TopSlotAt(px,py);
                        if(slot<0||slot>=inks.Length)
                            throw new InvalidOperationException("Uncovered flag raster sample.");
                        var ink=inks[slot];
                        r+=ink.R;g+=ink.G;b+=ink.B;
                    }
                int i=(y*Width+x)*3;
                pixels[i]=(byte)((r+count/2)/count);
                pixels[i+1]=(byte)((g+count/2)/count);
                pixels[i+2]=(byte)((b+count/2)/count);
            }

        return Image.CreateFromData(Width,Height,false,Image.Format.Rgb8,pixels);
    }
}

/// <summary>Bounded, scene-owned LRU of native textures. Call on the Godot
/// main thread only, at roster/preview setup or when the descriptor changes.
/// Consumers reuse the returned resource; never call per frame. Eviction
/// drops our reference only, not a texture still held by a UI consumer.</summary>
internal sealed class GaFlagTextureCache
{
    internal const int DefaultCapacity=64;
    private readonly int capacity;
    private readonly Dictionary<string,LinkedListNode<Entry>> entries=new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> recent=new();
    private sealed record Entry(string Key,ImageTexture Texture);

    internal GaFlagTextureCache(int capacity=DefaultCapacity)
    {
        if(capacity<1||capacity>DefaultCapacity)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity=capacity;
    }

    internal int Count=>entries.Count;
    internal int RenderCount { get; private set; }

    internal ImageTexture Get(GaFlagDescriptor flag)
    {
        // Validate even on hit: an invalid owner cannot borrow a valid
        // descriptor's texture. Owner is not part of the visual cache key.
        GaFlagRenderer.Validate(flag);
        string key=flag.CatalogVersion+":"+flag.GeneratorVersion+":"+
            GaFlagRenderer.Version+":"+flag.Signature;
        if(entries.TryGetValue(key,out var node))
        {
            recent.Remove(node);
            recent.AddFirst(node);
            return node.Value.Texture;
        }

        using var image=GaFlagRenderer.Render(flag);
        var texture=ImageTexture.CreateFromImage(image);
        if(texture.GetWidth()!=GaFlagRenderer.Width||texture.GetHeight()!=GaFlagRenderer.Height)
            throw new InvalidOperationException("Flag texture dimensions differ from raster.");
        RenderCount++;
        var added=recent.AddFirst(new Entry(key,texture));
        entries.Add(key,added);
        if(entries.Count>capacity)
        {
            var last=recent.Last!;
            entries.Remove(last.Value.Key);
            recent.RemoveLast();
        }
        return texture;
    }

    internal void Clear()
    {
        entries.Clear();
        recent.Clear();
    }
}
