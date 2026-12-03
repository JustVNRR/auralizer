using System.Globalization;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Services;

public sealed record OrchestraWorkPreset(
    string WorkGroup,
    string DisplayName,
    int TrackCount,
    double DurationSeconds)
{
    public string SummaryLabel => string.Format(
        CultureInfo.InvariantCulture,
        "{0} ({1} pistes · {2:F0} s)",
        DisplayName,
        TrackCount,
        DurationSeconds);
}

public sealed record OrchestraDeskPlacement(
    AudioSource Source,
    Vector3D Position,
    string SectionName,
    string ColorHex);

/// <summary>
/// Construit les presets d'orchestre multipistes PHENICX et calcule le déploiement symphonique en arc sur la scène.
/// </summary>
public sealed class OrchestraPresetService
{
    public static IReadOnlyList<OrchestraWorkPreset> GetAvailablePresets(IEnumerable<AudioSource> catalogSources)
    {
        ArgumentNullException.ThrowIfNull(catalogSources);

        return catalogSources
            .Where(s => !string.IsNullOrWhiteSpace(s.WorkGroup))
            .GroupBy(s => s.WorkGroup!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                int count = g.Count();
                double duration = g.Max(s => s.Format.DurationSeconds);
                return new OrchestraWorkPreset(g.Key, g.Key, count, duration);
            })
            .OrderBy(p => p.TrackCount)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<OrchestraDeskPlacement> BuildOrchestraLayout(
        string workGroup,
        IEnumerable<AudioSource> catalogSources,
        BoundingBox3D roomBounds,
        Vector3D listenerPosition,
        Vector3D listenerForward)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workGroup);
        ArgumentNullException.ThrowIfNull(catalogSources);

        List<AudioSource> tracks = catalogSources
            .Where(s => string.Equals(s.WorkGroup?.Trim(), workGroup.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (tracks.Count == 0)
        {
            return [];
        }

        Vector3D flatForward = new Vector3D(listenerForward.X, 0f, listenerForward.Z).Normalize();
        if (flatForward.Length() <= 1e-4f)
        {
            flatForward = Vector3D.ForwardDefault;
        }

        Vector3D right = Vector3D.Cross(flatForward, Vector3D.UnitY).Normalize();
        if (right.Length() <= 1e-4f)
        {
            right = new Vector3D(1f, 0f, 0f);
        }

        bool hasRoom = roomBounds.BoxVolume > 1e-2f;
        float floorY = hasRoom ? roomBounds.Min.Y : 0f;

        // Adapter l'échelle de scène aux dimensions utiles de la salle pour éviter tout écrasement sur les murs.
        float availableSpan = hasRoom
            ? MathF.Min(roomBounds.Size.X, roomBounds.Size.Z)
            : 18f;
        float radiusScale = hasRoom
            ? Math.Clamp((availableSpan - 1.5f) / 14f, 0.35f, 1.35f)
            : 1.0f;

        Dictionary<StageSection, List<AudioSource>> buckets = new();
        foreach (StageSection section in Enum.GetValues<StageSection>())
        {
            buckets[section] = [];
        }

        foreach (AudioSource track in tracks)
        {
            StageSection section = ClassifySection(track);
            buckets[section].Add(track);
        }

        List<OrchestraDeskPlacement> placements = new(tracks.Count);

        foreach ((StageSection section, List<AudioSource> group) in buckets)
        {
            if (group.Count == 0)
            {
                continue;
            }

            SectionSpec spec = GetSectionSpec(section);
            for (int i = 0; i < group.Count; i++)
            {
                float t = group.Count == 1 ? 0.5f : (float)i / (group.Count - 1);
                float angleDeg = spec.StartAngleDeg + (t * (spec.EndAngleDeg - spec.StartAngleDeg));
                float angleRad = angleDeg * (MathF.PI / 180f);

                // Légère alternance en profondeur si de nombreux pupitres partagent le même arc (ex. 12 violons Bruckner)
                float rowStagger = group.Count > 4 ? (i % 2) * 0.65f : 0f;
                float radius = (spec.BaseRadiusMeters + rowStagger) * radiusScale;

                Vector3D rawPos = listenerPosition
                    + (flatForward * (radius * MathF.Cos(angleRad)))
                    + (right * (radius * MathF.Sin(angleRad)));

                Vector3D finalPos = new(rawPos.X, floorY, rawPos.Z);
                if (hasRoom)
                {
                    float marginX = MathF.Min(0.55f, roomBounds.Size.X * 0.15f);
                    float marginZ = MathF.Min(0.55f, roomBounds.Size.Z * 0.15f);
                    finalPos = new Vector3D(
                        Math.Clamp(finalPos.X, roomBounds.Min.X + marginX, roomBounds.Max.X - marginX),
                        floorY,
                        Math.Clamp(finalPos.Z, roomBounds.Min.Z + marginZ, roomBounds.Max.Z - marginZ));
                }

                AudioSource src = group[i];
                placements.Add(new OrchestraDeskPlacement(
                    src,
                    finalPos,
                    spec.DisplayName,
                    InferSectionColorHex(src.InstrumentType, src.Category, src.Name)));
            }
        }

        return placements;
    }

    public static IReadOnlyList<OrchestraDeskPlacement> BuildOrchestraLayoutOnStage(
        string workGroup,
        IEnumerable<AudioSource> catalogSources,
        RoomStageZone stage,
        BoundingBox3D roomBounds,
        Func<float, float, float, float>? sampleFloorY = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workGroup);
        ArgumentNullException.ThrowIfNull(catalogSources);

        List<AudioSource> tracks = catalogSources
            .Where(s => string.Equals(s.WorkGroup?.Trim(), workGroup.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (tracks.Count == 0)
        {
            return [];
        }

        Vector3D toAudience = stage.NormalizedForward;
        Vector3D toBackstage = toAudience * -1f;
        Vector3D audienceRight = stage.AudienceRight;

        float halfWidth = MathF.Max(1.0f, stage.WidthMeters * 0.46f);
        float usableDepth = MathF.Max(1.0f, stage.DepthMeters * 0.88f);
        Vector3D frontEdgeCenter = stage.Center + (toAudience * (stage.DepthMeters * 0.44f));
        bool hasRoomBounds = roomBounds.BoxVolume > 1e-2f;

        Dictionary<StageSection, List<AudioSource>> buckets = new();
        foreach (StageSection section in Enum.GetValues<StageSection>())
        {
            buckets[section] = [];
        }

        foreach (AudioSource track in tracks)
        {
            StageSection section = ClassifySection(track);
            buckets[section].Add(track);
        }

        List<OrchestraDeskPlacement> placements = new(tracks.Count);

        foreach ((StageSection section, List<AudioSource> group) in buckets)
        {
            if (group.Count == 0)
            {
                continue;
            }

            StageCoordinates coords = GetStageSectionCoordinates(section);
            for (int i = 0; i < group.Count; i++)
            {
                float t = group.Count == 1 ? 0.5f : (float)i / (group.Count - 1);
                float lat = coords.LateralStart + (t * (coords.LateralEnd - coords.LateralStart));
                float stagger = group.Count > 4 ? (i % 2) * 0.11f : 0f;
                float depthFrac = Math.Clamp(
                    coords.DepthFraction + stagger + (0.06f * (1f - (lat * lat))),
                    0.08f,
                    0.95f);

                Vector3D rawPos = frontEdgeCenter
                    + (toBackstage * (depthFrac * usableDepth))
                    + (audienceRight * (lat * halfWidth));

                float finalX = rawPos.X;
                float finalZ = rawPos.Z;
                if (hasRoomBounds)
                {
                    float marginX = MathF.Min(0.45f, roomBounds.Size.X * 0.12f);
                    float marginZ = MathF.Min(0.45f, roomBounds.Size.Z * 0.12f);
                    finalX = Math.Clamp(finalX, roomBounds.Min.X + marginX, roomBounds.Max.X - marginX);
                    finalZ = Math.Clamp(finalZ, roomBounds.Min.Z + marginZ, roomBounds.Max.Z - marginZ);
                }

                float finalY = sampleFloorY?.Invoke(finalX, finalZ, stage.Center.Y) ?? stage.Center.Y;
                Vector3D finalPos = new(
                    MathF.Round(finalX, 3),
                    MathF.Round(finalY, 3),
                    MathF.Round(finalZ, 3));

                AudioSource src = group[i];
                placements.Add(new OrchestraDeskPlacement(
                    src,
                    finalPos,
                    coords.DisplayName,
                    InferSectionColorHex(src.InstrumentType, src.Category, src.Name)));
            }
        }

        return placements;
    }

    public static string InferSectionColorHex(string? instrumentType, string? category, string? name)
    {
        string combined = $"{instrumentType} {category} {name}".ToUpperInvariant();
        if (combined.Contains("FLUTE", StringComparison.Ordinal) ||
            combined.Contains("FLÛTE", StringComparison.Ordinal) ||
            combined.Contains("OBOE", StringComparison.Ordinal) ||
            combined.Contains("HAUTBOIS", StringComparison.Ordinal) ||
            combined.Contains("CLARINET", StringComparison.Ordinal) ||
            combined.Contains("BASSOON", StringComparison.Ordinal) ||
            combined.Contains("BASSON", StringComparison.Ordinal) ||
            combined.Contains("WOODWIND", StringComparison.Ordinal))
        {
            return "#22A699";
        }

        if (combined.Contains("VIOLIN", StringComparison.Ordinal) ||
            combined.Contains("VIOLON", StringComparison.Ordinal) ||
            combined.Contains("VIOLA", StringComparison.Ordinal) ||
            combined.Contains("CELLO", StringComparison.Ordinal) ||
            combined.Contains("BASS", StringComparison.Ordinal) ||
            combined.Contains("HARP", StringComparison.Ordinal) ||
            combined.Contains("STRING", StringComparison.Ordinal) ||
            combined.Contains("CORDE", StringComparison.Ordinal))
        {
            return "#D97736";
        }

        if (combined.Contains("HORN", StringComparison.Ordinal) ||
            combined.Contains("TRUMPET", StringComparison.Ordinal) ||
            combined.Contains("TROMP", StringComparison.Ordinal) ||
            combined.Contains("TROMB", StringComparison.Ordinal) ||
            combined.Contains("TUBA", StringComparison.Ordinal) ||
            combined.Contains("BRASS", StringComparison.Ordinal) ||
            combined.Contains("CUIVRE", StringComparison.Ordinal))
        {
            return "#EAB308";
        }

        if (combined.Contains("TIMP", StringComparison.Ordinal) ||
            combined.Contains("PERC", StringComparison.Ordinal) ||
            combined.Contains("DRUM", StringComparison.Ordinal) ||
            combined.Contains("CYMB", StringComparison.Ordinal))
        {
            return "#E05A47";
        }

        if (combined.Contains("VOICE", StringComparison.Ordinal) ||
            combined.Contains("VOIX", StringComparison.Ordinal))
        {
            return "#A855F7";
        }

        return "#38BDF8";
    }

    private static StageSection ClassifySection(AudioSource track)
    {
        string text = $"{track.InstrumentType} {track.Name}".ToLowerInvariant();
        if (text.Contains("doublebass", StringComparison.Ordinal) || text.Contains("contrabass", StringComparison.Ordinal))
        {
            return StageSection.DoubleBasses;
        }
        if (text.Contains("cello", StringComparison.Ordinal) || text.Contains("violoncelle", StringComparison.Ordinal))
        {
            return StageSection.Cellos;
        }
        if (text.Contains("viola", StringComparison.Ordinal) || text.Contains("alto", StringComparison.Ordinal))
        {
            return StageSection.Violas;
        }
        if (text.Contains("violin", StringComparison.Ordinal) || text.Contains("violon", StringComparison.Ordinal))
        {
            return StageSection.Violins;
        }
        if (text.Contains("flute", StringComparison.Ordinal) || text.Contains("oboe", StringComparison.Ordinal))
        {
            return StageSection.WoodwindsFront;
        }
        if (text.Contains("clarinet", StringComparison.Ordinal) || text.Contains("bassoon", StringComparison.Ordinal))
        {
            return StageSection.WoodwindsBack;
        }
        if (text.Contains("horn", StringComparison.Ordinal))
        {
            return StageSection.Horns;
        }
        if (text.Contains("trumpet", StringComparison.Ordinal))
        {
            return StageSection.Trumpets;
        }

        return StageSection.PercussionAndOther;
    }

    private static SectionSpec GetSectionSpec(StageSection section) => section switch
    {
        StageSection.Violins => new("Cordes (Violons)", 2.8f, -66f, -14f),
        StageSection.Violas => new("Cordes (Altos)", 3.5f, -10f, 22f),
        StageSection.Cellos => new("Cordes (Violoncelles)", 2.9f, 24f, 64f),
        StageSection.DoubleBasses => new("Cordes (Contrebasses)", 4.4f, 44f, 74f),
        StageSection.WoodwindsFront => new("Bois (Flûtes / Hautbois)", 5.0f, -28f, 24f),
        StageSection.WoodwindsBack => new("Bois (Clarinettes / Bassons)", 6.1f, -32f, 28f),
        StageSection.Horns => new("Cuivres (Cors)", 7.4f, -48f, -8f),
        StageSection.Trumpets => new("Cuivres (Trompettes)", 7.5f, 10f, 46f),
        _ => new("Ensemble / Percussions", 8.0f, -12f, 12f),
    };

    private enum StageSection
    {
        Violins,
        Violas,
        Cellos,
        DoubleBasses,
        WoodwindsFront,
        WoodwindsBack,
        Horns,
        Trumpets,
        PercussionAndOther,
    }

    private readonly record struct SectionSpec(
        string DisplayName,
        float BaseRadiusMeters,
        float StartAngleDeg,
        float EndAngleDeg);

    private readonly record struct StageCoordinates(
        string DisplayName,
        float DepthFraction,
        float LateralStart,
        float LateralEnd);

    private static StageCoordinates GetStageSectionCoordinates(StageSection section) => section switch
    {
        StageSection.Violins => new("Cordes (Violons)", 0.16f, -0.88f, -0.14f),
        StageSection.Violas => new("Cordes (Altos)", 0.24f, -0.06f, 0.34f),
        StageSection.Cellos => new("Cordes (Violoncelles)", 0.18f, 0.36f, 0.84f),
        StageSection.DoubleBasses => new("Cordes (Contrebasses)", 0.40f, 0.62f, 0.92f),
        StageSection.WoodwindsFront => new("Bois (Flûtes / Hautbois)", 0.52f, -0.38f, 0.38f),
        StageSection.WoodwindsBack => new("Bois (Clarinettes / Bassons)", 0.66f, -0.44f, 0.44f),
        StageSection.Horns => new("Cuivres (Cors)", 0.82f, -0.78f, -0.16f),
        StageSection.Trumpets => new("Cuivres (Trompettes)", 0.84f, 0.16f, 0.76f),
        _ => new("Ensemble / Percussions", 0.90f, -0.24f, 0.24f),
    };
}
