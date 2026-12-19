namespace GlobalArena.World;

// Read-only witness of the actual residual routing ledger. A mapped lake
// component may cover more than one physical spill basin; do not sum their
// supplies (downstream basins may receive the same water).
public sealed record SuefLakeAuditReading(StrategicCellId SelectedTile,int ComponentTiles,int ComponentBasins,
    int BasinLakeTiles,SuefLakeEquilibriumReading Equilibrium,long LocalSupplyRaw,long ImportedSupplyRaw,
    long LossOnMappedLakeRaw,long LossOutsideMappedLakeRaw,double MeanDepthRaw,
    IReadOnlyList<SuefIntegratedRiverReading> BasinImports,
    IReadOnlyList<SuefIntegratedRiverReading> ComponentContacts,
    IReadOnlyList<SuefLakeAuditReach> OutletPath,
    StrategicVertexId CoastalTerminal,long CoastalReceiptRaw,
    bool? CanonicalOceanConnection,SuefOutletIncision? OriginalOutletIncision)
{
    public SuefLakeHydraulicReading? HydraulicCandidate {get;init;}
    public SuefConnectedLakeExpansion? ConnectedExpansion {get;init;}
}

public readonly record struct SuefLakeAuditReach(SuefIntegratedRiverReading Reading,bool Materialized,
    long ReceivingMouthRaw,long RequiredMouthRaw,long BranchMouthRaw,bool SameLakeReturn);

/// <summary>On-demand review only. No balance, drainage, visibility or
/// gameplay-mask changes; values remain in the kernel's raw index units.</summary>
public static class SuefLakeHydrologyAudit
{
    public static SuefLakeAuditReading? Read(SuefRetentionIntegratedCandidate surface,StrategicCellId tile,bool includeExpansion=false)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if(surface.Equilibrium is not { } eq)return null;
        var lakeRows=surface.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .ToDictionary(g=>g.Previous.Tile.FineStrategicCellId);
        if(!lakeRows.TryGetValue(tile,out var chosen))return null;
        var topology=surface.Source.World.PhysicalTopology;
        int I(ulong id)=>checked((int)id-1);
        var component=new HashSet<StrategicCellId>{tile};
        var pending=new Queue<StrategicCellId>();pending.Enqueue(tile);
        while(pending.TryDequeue(out var at))
            foreach(var next in topology.Cells[I(at.Value)].AdjacentCellIds)
                if(lakeRows.ContainsKey(next)&&component.Add(next))pending.Enqueue(next);
        var basinId=chosen.Previous.Basin;
        var basin=surface.Source.Basins.Single(b=>b.Id==basinId);
        var balance=eq.Basins.Single(r=>r.Basin==basinId);
        var members=basin.Vertices.ToHashSet();
        var imports=surface.Edges.Where(r=>members.Contains(r.Residual.To)&&!members.Contains(r.Residual.From))
            .OrderByDescending(r=>r.Residual.FlowRaw).ThenBy(r=>r.Residual.Edge.Value).ToArray();
        long local=members.Sum(v=>surface.Source.VertexLocalRunoffRaw[I(v.Value)]);
        long imported=imports.Sum(r=>r.Residual.FlowRaw);
        var basinTiles=lakeRows.Where(p=>p.Value.Previous.Basin==basinId).Select(p=>p.Key).ToHashSet();
        long visibleLoss=eq.Loss.Tiles.Where(t=>basinTiles.Contains(t.Tile.FineStrategicCellId)).Sum(t=>t.RequestedLossRaw);
        var componentVertices=component.SelectMany(id=>topology.Cells[I(id.Value)].IncidentVertexIds).ToHashSet();
        // Contact rows describe the mapped component, not a new water budget.
        var contacts=surface.Edges.Where(r=>componentVertices.Contains(r.Residual.From)!=componentVertices.Contains(r.Residual.To))
            .OrderByDescending(r=>r.Residual.FlowRaw).ThenBy(r=>r.Residual.Edge.Value).ToArray();
        var outgoing=surface.Edges.ToDictionary(r=>r.Residual.From);
        var path=new List<SuefLakeAuditReach>();
        var current=basin.OutletFrom;
        while(outgoing.TryGetValue(current,out var row))
        {
            var id=row.Residual.Edge;
            var mouth=surface.ReceivingMouths[id];
            long required=mouth.Lake&&surface.LakeOceanConnection?.ConnectedInlets.Contains(mouth.TerminalEdge)==true?
                surface.GameplayTributaryCutoffRaw!.Value:surface.GameplayMouthCutoffRaw!.Value;
            path.Add(new(row,surface.HasGameplayRiver(id),mouth.TerminalFlowRaw,required,mouth.BranchFlowRaw,
                surface.LakeCourseBoundaries?.SameLakeReturns.Contains(id)==true));
            current=row.Residual.To;
            if(path.Count>surface.Edges.Count)throw new InvalidOperationException("Cycle in audit route.");
        }
        var terminal=eq.Loss.Flow.Vertices.Single(v=>v.Vertex==current&&v.IsCoastalTerminal);
        var cuts=surface.Source.SharedRelief?.OutletIncisions;
        SuefOutletIncision? cut=cuts?.Where(c=>c.Edge==basin.OutletEdge).Select(c=>(SuefOutletIncision?)c).FirstOrDefault();
        var b=balance.Balance;
        double meanDepth=b.AreaMicro==0?0.0:b.StorageSumRaw*500_000.0/b.AreaMicro;
        var hydraulic=SuefLakeHydraulicCandidate.Evaluate(surface,basinId).Select(r=>(SuefLakeHydraulicReading?)r).SingleOrDefault();
        var expansion=includeExpansion&&hydraulic is { } h?SuefConnectedLakeExpansionCandidate.Evaluate(surface,h):null;
        return new(tile,component.Count,component.Select(id=>lakeRows[id].Previous.Basin).Distinct().Count(),
            basinTiles.Count,balance,local,imported,visibleLoss,b.LossRaw-visibleLoss,meanDepth,
            Array.AsReadOnly(imports),Array.AsReadOnly(contacts),path.AsReadOnly(),terminal.Vertex,terminal.RemainingRaw,
            surface.LakeOceanConnection is { } connection?connection.ConnectedLakes.Contains(component.OrderBy(id=>id.Value).First()):null,cut){HydraulicCandidate=hydraulic,ConnectedExpansion=expansion};
    }
}
