using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Display-only projection: a prepared order takes visual precedence
    // over the accepted activity, but never replaces it in the simulation.
    private readonly record struct WorkerMark(GaAtlasGlyph? Symbol,GaResourceGlyph? Resource,bool Draft)
    {
        internal Texture2D Icon=>Resource is { } r?GaResourceIconography.Get(r):
            GaAtlasIconography.Get(Symbol!.Value);
        internal Color Ink=>Resource is { } r?GaResourceIconography.Ink(r):
            GaAtlasIconography.Ink(Symbol!.Value);
    }
    private static readonly Color WorkerDraftInk=new("#f2c46e");
    private static WorkerMark AtlasMark(GaAtlasGlyph glyph,bool draft=false)=>new(glyph,null,draft);
    private static WorkerMark ResourceMark(PhysicalWorkerOccupation? occupation,bool draft=false)=>occupation switch
    {
        PhysicalWorkerOccupation.Agriculture=>new(null,GaResourceGlyph.Crop,draft),
        PhysicalWorkerOccupation.Forestry=>new(null,GaResourceGlyph.Wood,draft),
        PhysicalWorkerOccupation.Mining=>new(null,GaResourceGlyph.Stone,draft),
        _=>AtlasMark(GaAtlasGlyph.Produce,draft)
    };

    private WorkerMark ReadWorkerMark(SuefPlayerWorker worker)
    {
        if(_contextMoves.ContainsKey(worker.Worker))return AtlasMark(GaAtlasGlyph.Move,true);
        if(_contextDrafts.TryGetValue(worker.Worker,out var choice))
        {
            if(choice.RoadNeighbor.HasValue)return AtlasMark(GaAtlasGlyph.Road,true);
            if(choice.Action==SuefWorkerContextAction.Cultivate||choice.Action==SuefWorkerContextAction.Produce)
                return ResourceMark(choice.Occupation,true);
            return AtlasMark(GaAtlasGlyph.Build,true);
        }
        // Accepted follow-up starts only on the next E. The pending
        // resource mark must not depict already settled production.
        if(WorkerContextSession.PendingCultivationProduction(worker.Worker) is { } automatic)
            return ResourceMark(automatic.Occupation,true);
        return WorkerBadge(worker) switch
        {
            "Move"=>AtlasMark(GaAtlasGlyph.Move),
            "Road"=>AtlasMark(GaAtlasGlyph.Road),
            "Build"=>AtlasMark(GaAtlasGlyph.Build),
            "Idle"=>AtlasMark(GaAtlasGlyph.Idle),
            "Farm" or "Log" or "Mine"=>ResourceMark(worker.Occupation),
            _=>AtlasMark(GaAtlasGlyph.Produce)
        };
    }

    private WorkerMark GroupWorkerMark(IEnumerable<SuefPlayerWorker> group)
    {
        using var iterator=group.GetEnumerator();
        if(!iterator.MoveNext())return AtlasMark(GaAtlasGlyph.Idle);
        var first=ReadWorkerMark(iterator.Current);
        bool mixed=false,draft=first.Draft;
        while(iterator.MoveNext())
        {
            var next=ReadWorkerMark(iterator.Current);
            mixed|=next!=first;
            draft|=next.Draft;
        }
        return mixed?AtlasMark(GaAtlasGlyph.Mixed,draft):first;
    }

    private void DrawWorkerMark(Vector2 at,WorkerMark mark)
    {
        at=at.Round();
        _canvas.DrawCircle(at,12f,new Color("#20282c"));
        _canvas.DrawArc(at,11.5f,0,Mathf.Tau,24,
            mark.Draft?WorkerDraftInk:new Color("#657176"),1.5f,true);
        _canvas.DrawTextureRect(mark.Icon,new Rect2(at-new Vector2(9,9),new Vector2(18,18)),false,mark.Ink);
        if(mark.Draft)
        {
            // A separate small dot is a shape cue for pending orders,
            // not merely a change of color.
            _canvas.DrawCircle(at+new Vector2(8,-8),3.5f,new Color("#20282c"));
            _canvas.DrawCircle(at+new Vector2(8,-8),2.5f,WorkerDraftInk);
        }
    }

    private static string WorkerShortcut(SuefWorkerContextAction action)=>action switch
    {
        SuefWorkerContextAction.Cultivate=>"C",
        SuefWorkerContextAction.Produce=>"F",
        _=>""
    };

    private void TryWorkerShortcut(SuefWorkerContextAction action)
    {
        if(!_workerContextEnabled||_atlas||_geographyReview||!_actorSelected||
            ConstructionPlacementActive||PrimaryProspectingActive)return;
        // Fetch the same authoritative local choices used by the dock.
        // No guessing a target if a future rule admits multiple choices.
        var options=WorkerContextSession.WorkerContextChoices(_selected)
            .Where(c=>c.Action==action&&CanQueueContextChoice(c)).ToArray();
        if(options.Length!=1)
        {
            if(options.Length>1)OpenWorkerContext();
            return;
        }
        QueueWorkerDockChoice(options[0]);
    }
}
