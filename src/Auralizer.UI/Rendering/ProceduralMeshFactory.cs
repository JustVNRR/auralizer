using System.Globalization;
using System.Numerics;
using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.UI.Rendering;

public enum InstrumentArchetype
{
    Generic = 0,
    Strings = 1,
    Brass = 2,
    Woodwind = 3,
    Percussion = 4,
    Voice = 5,
    Violin = 6,
    Viola = 7,
    Cello = 8,
    DoubleBass = 9,
    Flute = 10,
    Oboe = 11,
    Clarinet = 12,
    Bassoon = 13,
    FrenchHorn = 14,
    Trumpet = 15,
    Trombone = 16,
    Tuba = 17,
    Harp = 18,
}

/// <summary>
/// Génère les maillages procéduraux d'instruments, l'avatar auditeur, les lignes de grille métrique et les arêtes de la maquette acoustique.
/// </summary>
public static class ProceduralMeshFactory
{
    public static InstrumentArchetype InferArchetype(
        string? instrumentType,
        string? category,
        string? name)
    {
        string combined = $"{instrumentType} {category} {name}".ToUpperInvariant();

        if (combined.Contains("VOICE", StringComparison.Ordinal) ||
            combined.Contains("VOIX", StringComparison.Ordinal) ||
            combined.Contains("VOCAL", StringComparison.Ordinal) ||
            combined.Contains("SOPRANO", StringComparison.Ordinal) ||
            combined.Contains("TENOR", StringComparison.Ordinal) ||
            combined.Contains("CHOIR", StringComparison.Ordinal) ||
            combined.Contains("CHORUS", StringComparison.Ordinal) ||
            combined.Contains("DROITS", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Voice;
        }

        if (combined.Contains("DOUBLEBASS", StringComparison.Ordinal) ||
            combined.Contains("DOUBLE BASS", StringComparison.Ordinal) ||
            combined.Contains("CONTRABASS", StringComparison.Ordinal) ||
            combined.Contains("CONTREBASSE", StringComparison.Ordinal))
        {
            return InstrumentArchetype.DoubleBass;
        }

        if (combined.Contains("BASSOON", StringComparison.Ordinal) ||
            combined.Contains("BASSON", StringComparison.Ordinal) ||
            combined.Contains("FAGOTT", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Bassoon;
        }

        if (combined.Contains("CELLO", StringComparison.Ordinal) ||
            combined.Contains("VIOLONCELLE", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Cello;
        }

        if (combined.Contains("VIOLA", StringComparison.Ordinal) ||
            combined.Contains("ALTO", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Viola;
        }

        if (combined.Contains("VIOLIN", StringComparison.Ordinal) ||
            combined.Contains("VIOLON", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Violin;
        }

        if (combined.Contains("HARP", StringComparison.Ordinal) ||
            combined.Contains("HARPE", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Harp;
        }

        if (combined.Contains("FLUTE", StringComparison.Ordinal) ||
            combined.Contains("FLÛTE", StringComparison.Ordinal) ||
            combined.Contains("PICCOLO", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Flute;
        }

        if (combined.Contains("OBOE", StringComparison.Ordinal) ||
            combined.Contains("HAUTBOIS", StringComparison.Ordinal) ||
            combined.Contains("COR ANGLAIS", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Oboe;
        }

        if (combined.Contains("CLARINET", StringComparison.Ordinal) ||
            combined.Contains("CLARINETTE", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Clarinet;
        }

        if (combined.Contains("TROMBONE", StringComparison.Ordinal) ||
            combined.Contains("TROMB", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Trombone;
        }

        if (combined.Contains("TUBA", StringComparison.Ordinal) ||
            combined.Contains("SOUSAPHONE", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Tuba;
        }

        if (combined.Contains("TRUMPET", StringComparison.Ordinal) ||
            combined.Contains("TROMP", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Trumpet;
        }

        if (combined.Contains("HORN", StringComparison.Ordinal) ||
            HasWordToken(combined, "COR") ||
            HasWordToken(combined, "CORS"))
        {
            return InstrumentArchetype.FrenchHorn;
        }

        if (combined.Contains("TIMP", StringComparison.Ordinal) ||
            combined.Contains("PERC", StringComparison.Ordinal) ||
            combined.Contains("DRUM", StringComparison.Ordinal) ||
            combined.Contains("CYMB", StringComparison.Ordinal) ||
            combined.Contains("CAISSE", StringComparison.Ordinal) ||
            combined.Contains("TAMBOUR", StringComparison.Ordinal) ||
            combined.Contains("MARIMBA", StringComparison.Ordinal) ||
            combined.Contains("XYLOPH", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Percussion;
        }

        if (combined.Contains("STRING", StringComparison.Ordinal) ||
            combined.Contains("CORDE", StringComparison.Ordinal) ||
            combined.Contains("BASS", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Strings;
        }

        if (combined.Contains("BRASS", StringComparison.Ordinal) ||
            combined.Contains("CUIVRE", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Brass;
        }

        if (combined.Contains("WOODWIND", StringComparison.Ordinal) ||
            combined.Contains("BOIS", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Woodwind;
        }

        return InstrumentArchetype.Generic;
    }

    public static string FormatCompactInstrumentTag(
        string? instrumentType,
        string? category,
        string label)
    {
        string safeLabel = string.IsNullOrWhiteSpace(label) ? "Source" : label.Trim();
        int dashIdx = safeLabel.LastIndexOf('—');
        if (dashIdx < 0)
        {
            dashIdx = safeLabel.LastIndexOf('-');
        }

        string tail = dashIdx >= 0 && dashIdx + 1 < safeLabel.Length
            ? safeLabel[(dashIdx + 1)..].Trim()
            : safeLabel;

        InstrumentArchetype archetype = InferArchetype(instrumentType, category, safeLabel);
        string? prefix = archetype switch
        {
            InstrumentArchetype.Violin => "Vl",
            InstrumentArchetype.Viola => "Alt",
            InstrumentArchetype.Cello => "Vc",
            InstrumentArchetype.DoubleBass => "Cb",
            InstrumentArchetype.Flute => "Fl",
            InstrumentArchetype.Oboe => "Hb",
            InstrumentArchetype.Clarinet => "Cl",
            InstrumentArchetype.Bassoon => "Bn",
            InstrumentArchetype.FrenchHorn => "Cor",
            InstrumentArchetype.Trumpet => "Tpt",
            InstrumentArchetype.Trombone => "Tbn",
            InstrumentArchetype.Tuba => "Tba",
            InstrumentArchetype.Harp => "Hp",
            InstrumentArchetype.Percussion => "Timb",
            InstrumentArchetype.Voice => "Voix",
            InstrumentArchetype.Strings => "Cord",
            InstrumentArchetype.Brass => "Cuiv",
            InstrumentArchetype.Woodwind => "Bois",
            _ => null,
        };

        if (prefix is null)
        {
            return tail.Length <= 10 ? tail : $"{tail[..9]}…";
        }

        string digits = ExtractTrailingDigits(tail);
        return digits.Length > 0 ? $"{prefix} {digits}" : prefix;
    }

    private static bool HasWordToken(string upperText, string token)
    {
        int start = -1;
        for (int i = 0; i <= upperText.Length; i++)
        {
            bool isLetter = i < upperText.Length && char.IsLetter(upperText[i]);
            if (isLetter && start < 0)
            {
                start = i;
            }
            else if (!isLetter && start >= 0)
            {
                if (upperText.AsSpan(start, i - start).Equals(token.AsSpan(), StringComparison.Ordinal))
                {
                    return true;
                }

                start = -1;
            }
        }

        return false;
    }

    private static string ExtractTrailingDigits(string text)
    {
        int end = text.Length;
        while (end > 0 && !char.IsDigit(text[end - 1]))
        {
            if (!char.IsWhiteSpace(text[end - 1]))
            {
                break;
            }

            end--;
        }

        int start = end;
        while (start > 0 && char.IsDigit(text[start - 1]))
        {
            start--;
        }

        return start < end ? text[start..end] : string.Empty;
    }

    public static VisualMeshData CreateInstrumentMesh(InstrumentArchetype archetype)
    {
        MeshBuilder builder = new();

        switch (archetype)
        {
            case InstrumentArchetype.Violin:
            case InstrumentArchetype.Strings:
                BuildViolinOrViolaMesh(
                    builder,
                    bodyHeight: 0.38f,
                    lowerWidth: 0.22f,
                    waistWidth: 0.12f,
                    upperWidth: 0.18f,
                    depth: 0.06f,
                    standHeight: 0.50f,
                    topColor: new Vector3(0.84f, 0.50f, 0.18f),
                    ribColor: new Vector3(0.54f, 0.28f, 0.10f));
                break;

            case InstrumentArchetype.Viola:
                BuildViolinOrViolaMesh(
                    builder,
                    bodyHeight: 0.46f,
                    lowerWidth: 0.26f,
                    waistWidth: 0.14f,
                    upperWidth: 0.22f,
                    depth: 0.07f,
                    standHeight: 0.52f,
                    topColor: new Vector3(0.66f, 0.29f, 0.13f),
                    ribColor: new Vector3(0.42f, 0.17f, 0.08f));
                break;

            case InstrumentArchetype.Cello:
                BuildUprightStringMesh(
                    builder,
                    endpinHeight: 0.28f,
                    bodyHeight: 0.78f,
                    lowerWidth: 0.44f,
                    waistWidth: 0.24f,
                    upperWidth: 0.36f,
                    depth: 0.15f,
                    neckLength: 0.40f,
                    topColor: new Vector3(0.74f, 0.36f, 0.15f),
                    ribColor: new Vector3(0.46f, 0.20f, 0.08f),
                    slopingShoulders: false);
                break;

            case InstrumentArchetype.DoubleBass:
                BuildUprightStringMesh(
                    builder,
                    endpinHeight: 0.30f,
                    bodyHeight: 1.12f,
                    lowerWidth: 0.62f,
                    waistWidth: 0.34f,
                    upperWidth: 0.48f,
                    depth: 0.23f,
                    neckLength: 0.50f,
                    topColor: new Vector3(0.44f, 0.21f, 0.10f),
                    ribColor: new Vector3(0.28f, 0.12f, 0.06f),
                    slopingShoulders: true);
                break;

            case InstrumentArchetype.Flute:
                BuildFluteMesh(builder);
                break;

            case InstrumentArchetype.Oboe:
                BuildOboeMesh(builder);
                break;

            case InstrumentArchetype.Clarinet:
            case InstrumentArchetype.Woodwind:
                BuildClarinetMesh(builder);
                break;

            case InstrumentArchetype.Bassoon:
                BuildBassoonMesh(builder);
                break;

            case InstrumentArchetype.FrenchHorn:
                BuildFrenchHornMesh(builder);
                break;

            case InstrumentArchetype.Trumpet:
            case InstrumentArchetype.Brass:
                BuildTrumpetMesh(builder);
                break;

            case InstrumentArchetype.Trombone:
                BuildTromboneMesh(builder);
                break;

            case InstrumentArchetype.Tuba:
                BuildTubaMesh(builder);
                break;

            case InstrumentArchetype.Harp:
                BuildHarpMesh(builder);
                break;

            case InstrumentArchetype.Percussion:
                BuildPercussionMesh(builder);
                break;

            case InstrumentArchetype.Voice:
                BuildVoiceMesh(builder);
                break;

            default:
                BuildGenericMesh(builder);
                break;
        }

        return builder.Build($"instrument_{archetype}");
    }

    private static readonly Vector3 AccentStrings = new(0.85f, 0.47f, 0.21f);
    private static readonly Vector3 AccentWoodwinds = new(0.13f, 0.65f, 0.60f);
    private static readonly Vector3 AccentBrass = new(0.92f, 0.70f, 0.03f);
    private static readonly Vector3 AccentPercussion = new(0.88f, 0.35f, 0.28f);
    private static readonly Vector3 AccentVoice = new(0.66f, 0.33f, 0.97f);
    private static readonly Vector3 AccentGeneric = new(0.22f, 0.74f, 0.97f);
    private static readonly Vector3 StandMetal = new(0.16f, 0.18f, 0.22f);
    private static readonly Vector3 Ebony = new(0.11f, 0.10f, 0.12f);
    private static readonly Vector3 Chrome = new(0.84f, 0.87f, 0.91f);
    private static readonly Vector3 BrightBrass = new(0.95f, 0.79f, 0.26f);
    private static readonly Vector3 WarmBrass = new(0.88f, 0.68f, 0.20f);

    private static void AddTripodStand(MeshBuilder builder, float topY, float legSpan)
    {
        builder.AddCylinder(new Vector3(0f, 0.14f, 0f), new Vector3(0f, topY, 0f), 0.016f, 0.013f, 10, StandMetal);
        for (int i = 0; i < 3; i++)
        {
            float angle = (2f * MathF.PI * i) / 3f;
            Vector3 foot = new(MathF.Cos(angle) * legSpan, 0.03f, MathF.Sin(angle) * legSpan);
            builder.AddCylinder(new Vector3(0f, 0.16f, 0f), foot, 0.012f, 0.010f, 8, StandMetal);
        }
    }

    private static void BuildViolinOrViolaMesh(
        MeshBuilder builder,
        float bodyHeight,
        float lowerWidth,
        float waistWidth,
        float upperWidth,
        float depth,
        float standHeight,
        Vector3 topColor,
        Vector3 ribColor)
    {
        builder.AddPedestal(0.20f, AccentStrings);
        AddTripodStand(builder, standHeight, 0.18f);

        Vector3 bodyBottom = new(0f, standHeight, 0f);
        builder.AddWaistedStringBody(
            bodyBottom,
            bodyHeight,
            lowerWidth,
            waistWidth,
            upperWidth,
            depth,
            topColor,
            ribColor);

        // Cordier, chevalet, touche et volute en ébène sur la face +Z
        float frontZ = (depth * 0.5f) + 0.008f;
        builder.AddBox(new Vector3(0f, standHeight + (bodyHeight * 0.18f), frontZ), new Vector3(0.038f, bodyHeight * 0.24f, 0.014f), Ebony);
        builder.AddBox(new Vector3(0f, standHeight + (bodyHeight * 0.45f), frontZ + 0.006f), new Vector3(0.055f, 0.016f, 0.018f), new Vector3(0.90f, 0.80f, 0.62f));
        builder.AddBox(new Vector3(0f, standHeight + (bodyHeight * 0.88f), frontZ + 0.004f), new Vector3(0.036f, bodyHeight * 0.72f, 0.016f), Ebony);
        builder.AddCylinder(
            new Vector3(0f, standHeight + bodyHeight, 0f),
            new Vector3(0f, standHeight + bodyHeight + 0.20f, 0f),
            0.016f,
            0.014f,
            10,
            ribColor);
        builder.AddSphere(new Vector3(0f, standHeight + bodyHeight + 0.22f, 0f), 0.028f, 12, 8, ribColor);

        // Archet incliné devant l'instrument
        Vector3 bowStart = new(-lowerWidth * 0.72f, standHeight + (bodyHeight * 0.25f), frontZ + 0.025f);
        Vector3 bowEnd = new(lowerWidth * 0.78f, standHeight + (bodyHeight * 0.75f), frontZ + 0.035f);
        builder.AddCylinder(bowStart, bowEnd, 0.007f, 0.005f, 8, new Vector3(0.55f, 0.26f, 0.10f));
        builder.AddCylinder(bowStart + new Vector3(0f, -0.018f, 0f), bowEnd + new Vector3(0f, -0.014f, 0f), 0.003f, 0.003f, 6, new Vector3(0.95f, 0.92f, 0.85f));
    }

    private static void BuildUprightStringMesh(
        MeshBuilder builder,
        float endpinHeight,
        float bodyHeight,
        float lowerWidth,
        float waistWidth,
        float upperWidth,
        float depth,
        float neckLength,
        Vector3 topColor,
        Vector3 ribColor,
        bool slopingShoulders)
    {
        builder.AddPedestal(0.24f, AccentStrings);
        builder.AddCylinder(new Vector3(0f, 0.025f, 0f), new Vector3(0f, endpinHeight, 0f), 0.013f, 0.015f, 10, Chrome);

        Vector3 bodyBottom = new(0f, endpinHeight, 0f);
        builder.AddWaistedStringBody(
            bodyBottom,
            bodyHeight,
            lowerWidth,
            waistWidth,
            upperWidth,
            depth,
            topColor,
            ribColor,
            slopingShoulders: slopingShoulders);

        float frontZ = (depth * 0.5f) + 0.012f;
        builder.AddBox(new Vector3(0f, endpinHeight + (bodyHeight * 0.17f), frontZ), new Vector3(lowerWidth * 0.16f, bodyHeight * 0.22f, 0.02f), Ebony);
        builder.AddBox(new Vector3(0f, endpinHeight + (bodyHeight * 0.44f), frontZ + 0.012f), new Vector3(lowerWidth * 0.22f, 0.022f, 0.03f), new Vector3(0.90f, 0.80f, 0.62f));
        builder.AddBox(new Vector3(0f, endpinHeight + (bodyHeight * 0.92f), frontZ + 0.006f), new Vector3(lowerWidth * 0.14f, bodyHeight * 0.62f, 0.024f), Ebony);

        float scrollBaseY = endpinHeight + bodyHeight + neckLength;
        builder.AddCylinder(new Vector3(0f, endpinHeight + bodyHeight, 0f), new Vector3(0f, scrollBaseY, 0f), 0.026f, 0.022f, 10, ribColor);
        builder.AddSphere(new Vector3(0f, scrollBaseY + 0.045f, 0f), 0.048f, 12, 8, ribColor);
        builder.AddCylinder(new Vector3(-0.06f, scrollBaseY - 0.04f, 0f), new Vector3(0.06f, scrollBaseY - 0.04f, 0f), 0.009f, 0.009f, 8, BrightBrass);

        // Archet horizontal posé en biais sur les cordes
        Vector3 bowStart = new(-lowerWidth * 0.78f, endpinHeight + (bodyHeight * 0.42f), frontZ + 0.038f);
        Vector3 bowEnd = new(lowerWidth * 0.78f, endpinHeight + (bodyHeight * 0.48f), frontZ + 0.045f);
        builder.AddCylinder(bowStart, bowEnd, 0.009f, 0.007f, 8, new Vector3(0.55f, 0.25f, 0.10f));
        builder.AddCylinder(bowStart + new Vector3(0f, -0.022f, 0f), bowEnd + new Vector3(0f, -0.022f, 0f), 0.004f, 0.004f, 6, new Vector3(0.95f, 0.92f, 0.85f));
    }

    private static void BuildFluteMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.20f, AccentWoodwinds);
        AddTripodStand(builder, 1.15f, 0.18f);

        // Tube horizontal en argent poli orienté latéralement (largeur X ~ 0.76 m)
        float y = 1.18f;
        builder.AddCylinder(new Vector3(-0.38f, y, 0.03f), new Vector3(0.38f, y, 0.03f), 0.022f, 0.022f, 16, Chrome);
        builder.AddBox(new Vector3(-0.26f, y + 0.022f, 0.03f), new Vector3(0.045f, 0.016f, 0.028f), Chrome);
        for (int i = 0; i < 7; i++)
        {
            float kx = -0.10f + (i * 0.065f);
            builder.AddCylinder(new Vector3(kx, y + 0.018f, 0.03f), new Vector3(kx, y + 0.034f, 0.03f), 0.014f, 0.014f, 10, new Vector3(0.94f, 0.96f, 0.99f));
        }
    }

    private static void BuildOboeMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.20f, AccentWoodwinds);
        AddTripodStand(builder, 0.56f, 0.18f);

        // Corps fin en ébène incliné vers l'avant (+Z)
        Vector3 top = new(0f, 1.04f, -0.05f);
        Vector3 bellStart = new(0f, 0.34f, 0.19f);
        Vector3 bellEnd = new(0f, 0.25f, 0.22f);
        builder.AddCylinder(top, bellStart, 0.015f, 0.024f, 14, Ebony);
        builder.AddCylinder(bellStart, bellEnd, 0.024f, 0.038f, 14, Ebony);

        // Clétage argenté et anche double roseau
        builder.AddCylinder(new Vector3(0f, 0.92f, -0.005f), new Vector3(0f, 0.44f, 0.165f), 0.019f, 0.026f, 10, Chrome);
        builder.AddCylinder(new Vector3(0f, 1.04f, -0.05f), new Vector3(0f, 1.11f, -0.075f), 0.008f, 0.005f, 8, new Vector3(0.90f, 0.78f, 0.54f));
    }

    private static void BuildClarinetMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.20f, AccentWoodwinds);
        AddTripodStand(builder, 0.52f, 0.18f);

        // Corps cylindrique ébène incliné + pavillon évasé + bagues argentées
        Vector3 mouthpiece = new(0f, 1.00f, -0.06f);
        Vector3 bellTop = new(0f, 0.36f, 0.16f);
        Vector3 bellTip = new(0f, 0.23f, 0.21f);
        builder.AddCylinder(mouthpiece, bellTop, 0.024f, 0.026f, 16, Ebony);
        builder.AddCylinder(bellTop, bellTip, 0.026f, 0.064f, 16, Ebony);
        builder.AddCylinder(new Vector3(0f, 0.24f, 0.206f), new Vector3(0f, 0.225f, 0.212f), 0.066f, 0.068f, 16, Chrome);

        for (int i = 0; i < 4; i++)
        {
            float t = 0.22f + (i * 0.18f);
            Vector3 ringA = Vector3.Lerp(mouthpiece, bellTop, t);
            Vector3 ringB = Vector3.Lerp(mouthpiece, bellTop, t + 0.025f);
            builder.AddCylinder(ringA, ringB, 0.028f, 0.028f, 14, Chrome);
        }
    }

    private static void BuildBassoonMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.21f, AccentWoodwinds);
        Vector3 wood = new(0.57f, 0.18f, 0.13f);
        Vector3 ivory = new(0.96f, 0.94f, 0.89f);

        // Culasse basse + grande branche + petite branche (double tube acajou haut ~1.48 m)
        builder.AddCylinder(new Vector3(-0.02f, 0.16f, -0.02f), new Vector3(-0.02f, 1.44f, -0.02f), 0.036f, 0.042f, 16, wood);
        builder.AddCylinder(new Vector3(0.03f, 0.16f, 0.02f), new Vector3(0.03f, 1.04f, 0.02f), 0.030f, 0.028f, 14, wood);
        builder.AddBox(new Vector3(0.005f, 0.14f, 0f), new Vector3(0.11f, 0.08f, 0.08f), Chrome);

        // Anneau d'ivoire au sommet du pavillon
        builder.AddCylinder(new Vector3(-0.02f, 1.44f, -0.02f), new Vector3(-0.02f, 1.49f, -0.02f), 0.045f, 0.048f, 16, ivory);

        // Bocal en S argenté pointant vers l'avant (+Z)
        builder.AddTubePath(
            [
                new Vector3(0.03f, 1.04f, 0.02f),
                new Vector3(0.03f, 1.18f, 0.06f),
                new Vector3(0.03f, 1.24f, 0.17f),
                new Vector3(0.03f, 1.20f, 0.28f),
            ],
            0.011f,
            0.006f,
            10,
            Chrome);
    }

    private static void BuildFrenchHornMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.22f, AccentBrass);
        AddTripodStand(builder, 0.44f, 0.18f);

        // Boucle circulaire complète du cor d'harmonie dans le plan Y/X avec pavillon vers +X/+Z
        const int segments = 20;
        Vector3[] coil = new Vector3[segments + 1];
        Vector3 center = new(0f, 0.68f, 0f);
        float radius = 0.21f;
        for (int i = 0; i <= segments; i++)
        {
            float angle = (2f * MathF.PI * i) / segments;
            coil[i] = center + new Vector3(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius, 0f);
        }

        builder.AddTubePath(coil, 0.022f, 0.022f, 10, WarmBrass, closedLoop: false);
        builder.AddTubePath(
            [
                center + new Vector3(0.18f, -0.09f, 0.01f),
                center + new Vector3(0.27f, -0.17f, 0.10f),
                center + new Vector3(0.32f, -0.22f, 0.21f),
            ],
            0.032f,
            0.16f,
            16,
            BrightBrass);

        // 3 palettes centrales + embouchure vers +Z
        for (int i = -1; i <= 1; i++)
        {
            builder.AddCylinder(center + new Vector3(i * 0.055f, 0.02f, -0.02f), center + new Vector3(i * 0.055f, 0.02f, 0.03f), 0.022f, 0.022f, 10, Chrome);
        }

        builder.AddTubePath(
            [
                center + new Vector3(-0.18f, 0.05f, 0f),
                center + new Vector3(-0.24f, 0.11f, 0.14f),
            ],
            0.012f,
            0.009f,
            8,
            Chrome);
    }

    private static void BuildTrumpetMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.20f, AccentBrass);
        AddTripodStand(builder, 0.72f, 0.17f);

        // Corps horizontal pointant vers l'avant (+Z)
        float y = 0.78f;
        builder.AddCylinder(new Vector3(0f, y, -0.26f), new Vector3(0f, y, 0.20f), 0.018f, 0.024f, 14, BrightBrass);
        builder.AddCylinder(new Vector3(0f, y, 0.20f), new Vector3(0f, y, 0.36f), 0.024f, 0.105f, 16, BrightBrass);
        builder.AddTubePath(
            [
                new Vector3(0f, y - 0.07f, -0.22f),
                new Vector3(0f, y - 0.07f, 0.12f),
                new Vector3(0f, y, 0.14f),
            ],
            0.014f,
            0.014f,
            10,
            WarmBrass);

        // 3 pistons verticaux + embouchure
        for (int i = -1; i <= 1; i++)
        {
            float pz = i * 0.042f;
            builder.AddCylinder(new Vector3(0f, y - 0.06f, pz), new Vector3(0f, y + 0.075f, pz), 0.014f, 0.014f, 10, BrightBrass);
            builder.AddCylinder(new Vector3(0f, y + 0.075f, pz), new Vector3(0f, y + 0.092f, pz), 0.015f, 0.015f, 10, Chrome);
        }

        builder.AddCylinder(new Vector3(0f, y, -0.32f), new Vector3(0f, y, -0.26f), 0.018f, 0.009f, 10, Chrome);
    }

    private static void BuildTromboneMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.21f, AccentBrass);
        AddTripodStand(builder, 0.80f, 0.18f);

        // Longue coulisse en U vers +Z et pavillon vers +Z
        float y = 0.84f;
        builder.AddTubePath(
            [
                new Vector3(-0.04f, y, -0.32f),
                new Vector3(-0.04f, y, 0.56f),
                new Vector3(0.04f, y, 0.56f),
                new Vector3(0.04f, y, -0.24f),
            ],
            0.016f,
            0.016f,
            10,
            WarmBrass);
        builder.AddTubePath(
            [
                new Vector3(0.04f, y + 0.07f, -0.34f),
                new Vector3(0.04f, y + 0.07f, 0.12f),
            ],
            0.020f,
            0.028f,
            12,
            BrightBrass);
        builder.AddCylinder(new Vector3(0.04f, y + 0.07f, 0.12f), new Vector3(0.04f, y + 0.07f, 0.34f), 0.028f, 0.145f, 16, BrightBrass);
    }

    private static void BuildTubaMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.28f, AccentBrass);

        // Grand corps ovale enroulé vertical + immense pavillon dirigé vers le haut (+Y)
        builder.AddCylinder(new Vector3(0f, 0.10f, -0.05f), new Vector3(0f, 0.92f, -0.05f), 0.16f, 0.21f, 16, WarmBrass);
        builder.AddTubePath(
            [
                new Vector3(-0.18f, 0.16f, 0f),
                new Vector3(-0.22f, 0.56f, 0.04f),
                new Vector3(-0.14f, 0.92f, 0.02f),
                new Vector3(0.14f, 0.92f, -0.02f),
                new Vector3(0.20f, 0.48f, -0.02f),
                new Vector3(0.14f, 0.14f, 0f),
            ],
            0.036f,
            0.045f,
            12,
            BrightBrass);
        builder.AddCylinder(new Vector3(0f, 0.90f, 0f), new Vector3(0f, 1.56f, 0.06f), 0.085f, 0.27f, 18, BrightBrass);
    }

    private static void BuildHarpMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.28f, AccentStrings);
        Vector3 gold = new(0.88f, 0.72f, 0.26f);
        Vector3 wood = new(0.55f, 0.28f, 0.12f);

        // Colonne avant dorée, table d'harmonie inclinée et console en S
        builder.AddBox(new Vector3(0f, 0.08f, 0f), new Vector3(0.32f, 0.09f, 0.54f), wood);
        builder.AddCylinder(new Vector3(0f, 0.10f, 0.22f), new Vector3(0f, 1.76f, 0.22f), 0.035f, 0.028f, 12, gold);
        builder.AddCylinder(new Vector3(0f, 0.10f, -0.18f), new Vector3(0f, 1.24f, -0.26f), 0.09f, 0.04f, 12, wood);
        builder.AddTubePath(
            [
                new Vector3(0f, 1.76f, 0.22f),
                new Vector3(0f, 1.54f, 0.02f),
                new Vector3(0f, 1.38f, -0.14f),
                new Vector3(0f, 1.24f, -0.26f),
            ],
            0.034f,
            0.028f,
            10,
            gold);

        for (int i = 0; i < 8; i++)
        {
            float t = (i + 1) / 9f;
            float zTop = 0.22f - (t * 0.46f);
            float yTop = 1.72f - (t * 0.44f);
            float zBot = 0.18f - (t * 0.34f);
            float yBot = 0.16f + (t * 0.18f);
            builder.AddCylinder(new Vector3(0f, yBot, zBot), new Vector3(0f, yTop, zTop), 0.004f, 0.004f, 6, new Vector3(0.92f, 0.90f, 0.84f));
        }
    }

    private static void BuildPercussionMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.34f, AccentPercussion);
        AddTripodStand(builder, 0.36f, 0.30f);

        Vector3 copper = new(0.78f, 0.43f, 0.20f);
        Vector3 skin = new(0.95f, 0.92f, 0.84f);

        // Timbale en cuivre martelé + cerclage chromé + peau + 2 mailloches croisées
        builder.AddCylinder(new Vector3(0f, 0.28f, 0f), new Vector3(0f, 0.46f, 0f), 0.16f, 0.34f, 18, copper);
        builder.AddCylinder(new Vector3(0f, 0.46f, 0f), new Vector3(0f, 0.68f, 0f), 0.34f, 0.39f, 18, copper);
        builder.AddCylinder(new Vector3(0f, 0.68f, 0f), new Vector3(0f, 0.72f, 0f), 0.41f, 0.41f, 18, Chrome);
        builder.AddCylinder(new Vector3(0f, 0.715f, 0f), new Vector3(0f, 0.73f, 0f), 0.38f, 0.38f, 18, skin);

        for (int i = 0; i < 6; i++)
        {
            float a = (2f * MathF.PI * i) / 6f;
            float rx = MathF.Cos(a) * 0.405f;
            float rz = MathF.Sin(a) * 0.405f;
            builder.AddCylinder(new Vector3(rx, 0.44f, rz), new Vector3(rx, 0.72f, rz), 0.009f, 0.009f, 8, Chrome);
        }

        builder.AddCylinder(new Vector3(-0.22f, 0.75f, 0.16f), new Vector3(0.14f, 0.76f, -0.06f), 0.008f, 0.008f, 8, new Vector3(0.55f, 0.32f, 0.16f));
        builder.AddSphere(new Vector3(0.15f, 0.76f, -0.07f), 0.030f, 10, 8, skin);
        builder.AddCylinder(new Vector3(0.22f, 0.75f, 0.16f), new Vector3(-0.14f, 0.76f, -0.06f), 0.008f, 0.008f, 8, new Vector3(0.55f, 0.32f, 0.16f));
        builder.AddSphere(new Vector3(-0.15f, 0.76f, -0.07f), 0.030f, 10, 8, skin);
    }

    private static void BuildVoiceMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.24f, AccentVoice);
        AddTripodStand(builder, 1.46f, 0.22f);

        // Perche et micro studio + pupitre partition blanc
        builder.AddCylinder(new Vector3(0f, 1.46f, -0.08f), new Vector3(0f, 1.54f, 0.18f), 0.012f, 0.010f, 10, StandMetal);
        builder.AddCylinder(new Vector3(0f, 1.50f, 0.16f), new Vector3(0f, 1.56f, 0.22f), 0.022f, 0.022f, 12, StandMetal);
        builder.AddSphere(new Vector3(0f, 1.58f, 0.24f), 0.052f, 14, 10, Chrome);
        builder.AddOrientedBox(
            new Vector3(0f, 1.06f, 0.16f),
            new Vector3(0.40f, 0.28f, 0.018f),
            new Vector3(0f, 0.45f, 0.89f),
            Vector3.UnitY,
            new Vector3(0.94f, 0.94f, 0.91f));
    }

    private static void BuildGenericMesh(MeshBuilder builder)
    {
        builder.AddPedestal(0.24f, AccentGeneric);
        AddTripodStand(builder, 0.72f, 0.20f);
        builder.AddBox(new Vector3(0f, 0.92f, 0f), new Vector3(0.32f, 0.40f, 0.26f), new Vector3(0.18f, 0.22f, 0.28f));
        builder.AddCylinder(new Vector3(0f, 0.86f, 0.12f), new Vector3(0f, 0.86f, 0.15f), 0.095f, 0.095f, 16, AccentGeneric);
        builder.AddCylinder(new Vector3(0f, 1.04f, 0.12f), new Vector3(0f, 1.04f, 0.15f), 0.042f, 0.042f, 14, Chrome);
    }

    public static VisualMeshData CreateListenerAvatarMesh()
    {
        MeshBuilder builder = new();
        // Tête binaurale (origine au niveau des oreilles Y = 0)
        builder.AddSphere(Vector3.Zero, 0.14f, 16, 12, new Vector3(0.88f, 0.76f, 0.66f));
        // Oreille gauche (-X) et oreille droite (+X)
        builder.AddSphere(new Vector3(-0.15f, 0f, 0f), 0.06f, 12, 8, new Vector3(0.20f, 0.65f, 0.95f));
        builder.AddSphere(new Vector3(0.15f, 0f, 0f), 0.06f, 12, 8, new Vector3(0.95f, 0.38f, 0.32f));
        // Indicateur avant (-Z = direction regard)
        builder.AddCylinder(new Vector3(0f, 0f, -0.14f), new Vector3(0f, 0f, -0.34f), 0.055f, 0.008f, 10, new Vector3(0.25f, 0.90f, 0.58f));
        // Torse léger en dessous des oreilles
        builder.AddCylinder(new Vector3(0f, -0.55f, 0f), new Vector3(0f, -0.15f, 0f), 0.16f, 0.11f, 12, new Vector3(0.24f, 0.34f, 0.48f));
        return builder.Build("listener_avatar");
    }

    public static float[] BuildMetricGridLines(BoundingBox3D bounds, RoomStageZone? stage = null)
    {
        float extent = Math.Clamp(MathF.Ceiling(MathF.Max(bounds.Size.X, bounds.Size.Z) * 0.75f), 10f, 45f);
        int halfCount = (int)extent;
        float floorY = bounds.Size.Length() > 1e-3f ? bounds.Min.Y - 0.005f : 0f;

        List<float> lines = [];

        for (int i = -halfCount; i <= halfCount; i++)
        {
            bool isMajor = i % 5 == 0;
            Vector3 color = isMajor
                ? new Vector3(0.32f, 0.36f, 0.43f)
                : new Vector3(0.20f, 0.23f, 0.28f);

            AddLine(lines, new Vector3(i, floorY, -halfCount), new Vector3(i, floorY, halfCount), color);
            AddLine(lines, new Vector3(-halfCount, floorY, i), new Vector3(halfCount, floorY, i), color);
        }

        // Repère d'origine XYZ (1.5 m)
        AddLine(lines, new Vector3(0f, floorY + 0.01f, 0f), new Vector3(1.5f, floorY + 0.01f, 0f), new Vector3(0.95f, 0.25f, 0.25f));
        AddLine(lines, new Vector3(0f, floorY + 0.01f, 0f), new Vector3(0f, floorY + 1.51f, 0f), new Vector3(0.25f, 0.90f, 0.35f));
        AddLine(lines, new Vector3(0f, floorY + 0.01f, 0f), new Vector3(0f, floorY + 0.01f, 1.5f), new Vector3(0.25f, 0.55f, 0.98f));

        if (stage is { IsValid: true } s)
        {
            Vector3D fwd = s.NormalizedForward;
            Vector3D right = s.AudienceRight;
            float hw = s.WidthMeters * 0.5f;
            float hd = s.DepthMeters * 0.5f;
            float y = s.Center.Y + 0.04f;
            Vector3 stageColor = new(0.95f, 0.74f, 0.25f);

            Vector3 fl = ToVec3(s.Center + (fwd * hd) - (right * hw), y);
            Vector3 fr = ToVec3(s.Center + (fwd * hd) + (right * hw), y);
            Vector3 br = ToVec3(s.Center - (fwd * hd) + (right * hw), y);
            Vector3 bl = ToVec3(s.Center - (fwd * hd) - (right * hw), y);

            AddLine(lines, fl, fr, stageColor);
            AddLine(lines, fr, br, stageColor);
            AddLine(lines, br, bl, stageColor);
            AddLine(lines, bl, fl, stageColor);

            // Chevron discret en bord de scène indiquant le sens vers le public
            Vector3 frontMid = ToVec3(s.Center + (fwd * hd), y);
            Vector3 tip = ToVec3(s.Center + (fwd * (hd + 0.75f)), y);
            Vector3 leftWing = ToVec3(s.Center + (fwd * (hd + 0.25f)) - (right * 0.45f), y);
            Vector3 rightWing = ToVec3(s.Center + (fwd * (hd + 0.25f)) + (right * 0.45f), y);
            AddLine(lines, frontMid, tip, stageColor);
            AddLine(lines, tip, leftWing, stageColor);
            AddLine(lines, tip, rightWing, stageColor);
        }

        return [.. lines];
    }

    private static Vector3 ToVec3(Vector3D point, float overrideY)
        => new(point.X, overrideY, point.Z);

    public static float[] BuildGizmoLines(Vector3 origin, float length = 1.25f, GizmoAxis highlightedAxis = GizmoAxis.None)
    {
        List<float> lines = [];

        Vector3 xColor = highlightedAxis == GizmoAxis.X ? new Vector3(1f, 0.85f, 0.2f) : new Vector3(0.96f, 0.24f, 0.24f);
        Vector3 yColor = highlightedAxis == GizmoAxis.Y ? new Vector3(1f, 0.85f, 0.2f) : new Vector3(0.22f, 0.92f, 0.36f);
        Vector3 zColor = highlightedAxis == GizmoAxis.Z ? new Vector3(1f, 0.85f, 0.2f) : new Vector3(0.28f, 0.62f, 1.0f);

        Vector3 xEnd = origin + (Vector3.UnitX * length);
        Vector3 yEnd = origin + (Vector3.UnitY * length);
        Vector3 zEnd = origin + (Vector3.UnitZ * length);

        AddLine(lines, origin, xEnd, xColor);
        AddLine(lines, xEnd, xEnd + new Vector3(-0.14f, 0.08f, 0f), xColor);
        AddLine(lines, xEnd, xEnd + new Vector3(-0.14f, -0.08f, 0f), xColor);

        AddLine(lines, origin, yEnd, yColor);
        AddLine(lines, yEnd, yEnd + new Vector3(0.08f, -0.14f, 0f), yColor);
        AddLine(lines, yEnd, yEnd + new Vector3(-0.08f, -0.14f, 0f), yColor);

        AddLine(lines, origin, zEnd, zColor);
        AddLine(lines, zEnd, zEnd + new Vector3(0f, 0.08f, -0.14f), zColor);
        AddLine(lines, zEnd, zEnd + new Vector3(0f, -0.08f, -0.14f), zColor);

        return [.. lines];
    }

    public static string ComputeAcousticAbsorptionColorHex(float meanAbsorption, int materialId = 0)
    {
        float clamped = Math.Clamp(meanAbsorption, 0f, 1f);
        (float h, float s, float l) = clamped switch
        {
            < 0.10f => (212f, 0.56f, 0.72f),
            < 0.25f => (176f, 0.50f, 0.62f),
            < 0.50f => (38f, 0.78f, 0.58f),
            _ => (8f, 0.72f, 0.54f),
        };

        int variant = ((materialId % 3) + 3) % 3;
        float deltaL = (variant - 1) * 0.05f;
        float finalL = Math.Clamp(l + deltaL, 0.28f, 0.85f);
        Vector3 rgb = HslToRgb(h, s, finalL);

        int r = Math.Clamp((int)MathF.Round(rgb.X * 255f), 0, 255);
        int g = Math.Clamp((int)MathF.Round(rgb.Y * 255f), 0, 255);
        int b = Math.Clamp((int)MathF.Round(rgb.Z * 255f), 0, 255);
        return string.Create(CultureInfo.InvariantCulture, $"#{r:X2}{g:X2}{b:X2}");
    }

    public static float[] BuildAcousticSurfaceEdgeLines(VisualMeshData? acousticMesh)
    {
        if (acousticMesh is null || acousticMesh.SubMeshes.Count == 0)
        {
            return [];
        }

        Vector3 edgeColor = new(0.08f, 0.10f, 0.14f);
        List<float> lines = [];
        Dictionary<AcousticEdgeKey, AcousticEdgeAccum> edges = [];

        foreach (VisualSubMesh subMesh in acousticMesh.SubMeshes)
        {
            edges.Clear();
            ReadOnlySpan<float> verts = subMesh.InterleavedVertices.Span;
            ReadOnlySpan<uint> indices = subMesh.Indices.Span;
            int stride = VisualMeshData.VertexStrideFloats;

            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                int o0 = (int)indices[i] * stride;
                int o1 = (int)indices[i + 1] * stride;
                int o2 = (int)indices[i + 2] * stride;
                if (o0 + 2 >= verts.Length || o1 + 2 >= verts.Length || o2 + 2 >= verts.Length)
                {
                    continue;
                }

                Vector3 p0 = new(verts[o0], verts[o0 + 1], verts[o0 + 2]);
                Vector3 p1 = new(verts[o1], verts[o1 + 1], verts[o1 + 2]);
                Vector3 p2 = new(verts[o2], verts[o2 + 1], verts[o2 + 2]);

                Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                float lenSq = cross.LengthSquared();
                if (lenSq < 1e-10f)
                {
                    continue;
                }

                Vector3 normal = cross / MathF.Sqrt(lenSq);
                AccumulateAcousticEdge(edges, p0, p1, normal);
                AccumulateAcousticEdge(edges, p1, p2, normal);
                AccumulateAcousticEdge(edges, p2, p0, normal);
            }

            foreach (AcousticEdgeAccum edge in edges.Values)
            {
                if (edge.Count == 1 || edge.HasCrease)
                {
                    AddLine(lines, edge.Start, edge.End, edgeColor);
                }
            }
        }

        return [.. lines];
    }

    private static void AccumulateAcousticEdge(
        Dictionary<AcousticEdgeKey, AcousticEdgeAccum> edges,
        Vector3 start,
        Vector3 end,
        Vector3 faceNormal)
    {
        QuantizedPoint qa = QuantizePoint(start);
        QuantizedPoint qb = QuantizePoint(end);
        if (qa == qb)
        {
            return;
        }

        AcousticEdgeKey key = qa.CompareTo(qb) <= 0
            ? new AcousticEdgeKey(qa, qb)
            : new AcousticEdgeKey(qb, qa);

        if (!edges.TryGetValue(key, out AcousticEdgeAccum accum))
        {
            edges[key] = new AcousticEdgeAccum(start, end, faceNormal, 1, HasCrease: false);
            return;
        }

        bool isCrease = accum.HasCrease || Vector3.Dot(accum.FirstNormal, faceNormal) < 0.96f;
        edges[key] = accum with { Count = accum.Count + 1, HasCrease = isCrease };
    }

    private static QuantizedPoint QuantizePoint(Vector3 p)
        => new((int)MathF.Round(p.X * 1000f), (int)MathF.Round(p.Y * 1000f), (int)MathF.Round(p.Z * 1000f));

    private static Vector3 HslToRgb(float hueDegrees, float saturation, float lightness)
    {
        float c = (1f - MathF.Abs((2f * lightness) - 1f)) * saturation;
        float hPrime = ((hueDegrees % 360f) + 360f) % 360f / 60f;
        float x = c * (1f - MathF.Abs((hPrime % 2f) - 1f));
        float m = lightness - (c * 0.5f);

        (float r1, float g1, float b1) = hPrime switch
        {
            < 1f => (c, x, 0f),
            < 2f => (x, c, 0f),
            < 3f => (0f, c, x),
            < 4f => (0f, x, c),
            < 5f => (x, 0f, c),
            _ => (c, 0f, x),
        };

        return new Vector3(r1 + m, g1 + m, b1 + m);
    }

    private readonly record struct QuantizedPoint(int X, int Y, int Z) : IComparable<QuantizedPoint>
    {
        public int CompareTo(QuantizedPoint other)
        {
            int cx = X.CompareTo(other.X);
            if (cx != 0)
            {
                return cx;
            }

            int cy = Y.CompareTo(other.Y);
            return cy != 0 ? cy : Z.CompareTo(other.Z);
        }
    }

    private readonly record struct AcousticEdgeKey(QuantizedPoint A, QuantizedPoint B);

    private readonly record struct AcousticEdgeAccum(
        Vector3 Start,
        Vector3 End,
        Vector3 FirstNormal,
        int Count,
        bool HasCrease);

    private static void AddLine(List<float> target, Vector3 start, Vector3 end, Vector3 color)
    {
        target.Add(start.X);
        target.Add(start.Y);
        target.Add(start.Z);
        target.Add(color.X);
        target.Add(color.Y);
        target.Add(color.Z);

        target.Add(end.X);
        target.Add(end.Y);
        target.Add(end.Z);
        target.Add(color.X);
        target.Add(color.Y);
        target.Add(color.Z);
    }

    private sealed class MeshBuilder
    {
        private readonly List<float> _vertices = [];
        private readonly List<uint> _indices = [];
        private readonly List<Vector3D> _points = [];

        public void AddPedestal(float radius, Vector3 accentColor)
        {
            Vector3 darkBase = new(0.14f, 0.16f, 0.21f);
            AddCylinder(Vector3.Zero, new Vector3(0f, 0.024f, 0f), radius, radius * 0.96f, 20, darkBase);
            AddCylinder(new Vector3(0f, 0.022f, 0f), new Vector3(0f, 0.042f, 0f), radius * 0.84f, radius * 0.80f, 20, accentColor);
        }

        public void AddOrientedBox(Vector3 center, Vector3 size, Vector3 forward, Vector3 upHint, Vector3 color)
        {
            Vector3 fwd = forward.LengthSquared() > 1e-6f ? Vector3.Normalize(forward) : Vector3.UnitZ;
            Vector3 refUp = MathF.Abs(Vector3.Dot(fwd, Vector3.Normalize(upHint))) > 0.96f ? Vector3.UnitX : upHint;
            Vector3 right = Vector3.Normalize(Vector3.Cross(refUp, fwd));
            Vector3 up = Vector3.Cross(fwd, right);
            Vector3 h = size * 0.5f;

            Vector3 p000 = center - (right * h.X) - (up * h.Y) - (fwd * h.Z);
            Vector3 p001 = center - (right * h.X) - (up * h.Y) + (fwd * h.Z);
            Vector3 p010 = center - (right * h.X) + (up * h.Y) - (fwd * h.Z);
            Vector3 p011 = center - (right * h.X) + (up * h.Y) + (fwd * h.Z);
            Vector3 p100 = center + (right * h.X) - (up * h.Y) - (fwd * h.Z);
            Vector3 p101 = center + (right * h.X) - (up * h.Y) + (fwd * h.Z);
            Vector3 p110 = center + (right * h.X) + (up * h.Y) - (fwd * h.Z);
            Vector3 p111 = center + (right * h.X) + (up * h.Y) + (fwd * h.Z);

            AddQuad(p001, p101, p111, p011, color);
            AddQuad(p100, p000, p010, p110, color);
            AddQuad(p101, p100, p110, p111, color);
            AddQuad(p000, p001, p011, p010, color);
            AddQuad(p011, p111, p110, p010, color);
            AddQuad(p000, p100, p101, p001, color);
        }

        public void AddTubePath(
            ReadOnlySpan<Vector3> points,
            float radiusStart,
            float radiusEnd,
            int slices,
            Vector3 color,
            bool closedLoop = false)
        {
            if (points.Length < 2)
            {
                return;
            }

            int segmentCount = closedLoop ? points.Length : points.Length - 1;
            for (int i = 0; i < segmentCount; i++)
            {
                Vector3 a = points[i];
                Vector3 b = points[(i + 1) % points.Length];
                float t0 = (float)i / segmentCount;
                float t1 = (float)(i + 1) / segmentCount;
                float r0 = radiusStart + ((radiusEnd - radiusStart) * t0);
                float r1 = radiusStart + ((radiusEnd - radiusStart) * t1);
                AddCylinder(a, b, r0, r1, slices, color);
                if (i > 0 || closedLoop)
                {
                    AddSphere(a, r0 * 1.04f, Math.Max(8, slices / 2), 6, color);
                }
            }
        }

        public void AddWaistedStringBody(
            Vector3 bottomCenter,
            float bodyHeight,
            float lowerWidth,
            float waistWidth,
            float upperWidth,
            float depth,
            Vector3 topColor,
            Vector3 ribColor,
            bool slopingShoulders = false)
        {
            (float T, float HalfW)[] profile =
            [
                (0.00f, 0.22f * lowerWidth),
                (0.08f, 0.44f * lowerWidth),
                (0.24f, 0.50f * lowerWidth),
                (0.40f, 0.40f * lowerWidth),
                (0.52f, 0.50f * waistWidth),
                (0.64f, 0.44f * upperWidth),
                (0.78f, 0.50f * upperWidth),
                (0.92f, (slopingShoulders ? 0.25f : 0.36f) * upperWidth),
                (1.00f, (slopingShoulders ? 0.13f : 0.20f) * upperWidth),
            ];

            const int slices = 16;
            float halfDepth = depth * 0.5f;
            Vector3[][] rings = new Vector3[profile.Length][];

            for (int r = 0; r < profile.Length; r++)
            {
                float y = bottomCenter.Y + (profile[r].T * bodyHeight);
                float rx = profile[r].HalfW;
                float depthScale = r == 0 || r == profile.Length - 1 ? 0.85f : 1.0f;
                float rz = halfDepth * depthScale;

                rings[r] = new Vector3[slices];
                for (int s = 0; s < slices; s++)
                {
                    float theta = (2f * MathF.PI * s) / slices;
                    float cos = MathF.Cos(theta);
                    float sin = MathF.Sin(theta);
                    rings[r][s] = new Vector3(bottomCenter.X + (rx * cos), y, bottomCenter.Z + (rz * sin));
                }
            }

            // Éclisses latérales
            for (int r = 0; r < profile.Length - 1; r++)
            {
                for (int s = 0; s < slices; s++)
                {
                    int next = (s + 1) % slices;
                    float midSin = MathF.Sin((2f * MathF.PI * (s + 0.5f)) / slices);
                    Vector3 faceCol = MathF.Abs(midSin) > 0.65f ? topColor : ribColor;
                    AddQuad(rings[r][s], rings[r][next], rings[r + 1][next], rings[r + 1][s], faceCol);
                }
            }

            // Fermeture inférieure et supérieure du corps
            Vector3 topCenter = new(bottomCenter.X, bottomCenter.Y + bodyHeight, bottomCenter.Z);
            for (int s = 0; s < slices; s++)
            {
                int next = (s + 1) % slices;
                AddTriangle(bottomCenter, rings[0][next], rings[0][s], ribColor);
                AddTriangle(topCenter, rings[^1][s], rings[^1][next], ribColor);
            }

            // Deux ouïes en f sombres sur la table d'harmonie (+Z)
            Vector3 fHoleColor = new(0.12f, 0.06f, 0.04f);
            float fX = waistWidth * 0.44f;
            float fY = bottomCenter.Y + (bodyHeight * 0.47f);
            float fZ = bottomCenter.Z + halfDepth + 0.008f;
            AddBox(new Vector3(bottomCenter.X - fX, fY, fZ), new Vector3(lowerWidth * 0.045f, bodyHeight * 0.22f, 0.008f), fHoleColor);
            AddBox(new Vector3(bottomCenter.X + fX, fY, fZ), new Vector3(lowerWidth * 0.045f, bodyHeight * 0.22f, 0.008f), fHoleColor);
        }

        public void AddBox(Vector3 center, Vector3 size, Vector3 color)
        {
            Vector3 h = size * 0.5f;
            Vector3 p000 = center + new Vector3(-h.X, -h.Y, -h.Z);
            Vector3 p001 = center + new Vector3(-h.X, -h.Y, h.Z);
            Vector3 p010 = center + new Vector3(-h.X, h.Y, -h.Z);
            Vector3 p011 = center + new Vector3(-h.X, h.Y, h.Z);
            Vector3 p100 = center + new Vector3(h.X, -h.Y, -h.Z);
            Vector3 p101 = center + new Vector3(h.X, -h.Y, h.Z);
            Vector3 p110 = center + new Vector3(h.X, h.Y, -h.Z);
            Vector3 p111 = center + new Vector3(h.X, h.Y, h.Z);

            AddQuad(p001, p101, p111, p011, color); // +Z
            AddQuad(p100, p000, p010, p110, color); // -Z
            AddQuad(p101, p100, p110, p111, color); // +X
            AddQuad(p000, p001, p011, p010, color); // -X
            AddQuad(p011, p111, p110, p010, color); // +Y
            AddQuad(p000, p100, p101, p001, color); // -Y
        }

        public void AddCylinder(
            Vector3 start,
            Vector3 end,
            float radiusStart,
            float radiusEnd,
            int slices,
            Vector3 color)
        {
            Vector3 axis = end - start;
            float len = axis.Length();
            if (len < 1e-5f)
            {
                return;
            }

            Vector3 dir = axis / len;
            Vector3 upRef = MathF.Abs(dir.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 tangent = Vector3.Normalize(Vector3.Cross(upRef, dir));
            Vector3 bitangent = Vector3.Cross(dir, tangent);

            List<Vector3> ringStart = new(slices);
            List<Vector3> ringEnd = new(slices);

            for (int i = 0; i < slices; i++)
            {
                float angle = (2f * MathF.PI * i) / slices;
                Vector3 radial = (tangent * MathF.Cos(angle)) + (bitangent * MathF.Sin(angle));
                ringStart.Add(start + (radial * radiusStart));
                ringEnd.Add(end + (radial * radiusEnd));
            }

            for (int i = 0; i < slices; i++)
            {
                int next = (i + 1) % slices;
                AddQuad(ringStart[i], ringStart[next], ringEnd[next], ringEnd[i], color);
                AddTriangle(start, ringStart[next], ringStart[i], color);
                AddTriangle(end, ringEnd[i], ringEnd[next], color);
            }
        }

        public void AddSphere(Vector3 center, float radius, int slices, int stacks, Vector3 color)
        {
            for (int stack = 0; stack < stacks; stack++)
            {
                float phi0 = (MathF.PI * stack) / stacks;
                float phi1 = (MathF.PI * (stack + 1)) / stacks;

                for (int slice = 0; slice < slices; slice++)
                {
                    float theta0 = (2f * MathF.PI * slice) / slices;
                    float theta1 = (2f * MathF.PI * (slice + 1)) / slices;

                    Vector3 p00 = SpherePoint(center, radius, phi0, theta0);
                    Vector3 p10 = SpherePoint(center, radius, phi1, theta0);
                    Vector3 p11 = SpherePoint(center, radius, phi1, theta1);
                    Vector3 p01 = SpherePoint(center, radius, phi0, theta1);

                    if (stack == 0)
                    {
                        AddTriangle(p00, p10, p11, color);
                    }
                    else if (stack == stacks - 1)
                    {
                        AddTriangle(p00, p10, p01, color);
                    }
                    else
                    {
                        AddQuad(p00, p10, p11, p01, color);
                    }
                }
            }
        }

        public VisualMeshData Build(string name)
        {
            VisualSubMesh subMesh = new(
                name,
                _vertices.ToArray(),
                _indices.ToArray(),
                DoubleSided: true);
            BoundingBox3D bounds = BoundingBox3D.FromPoints(_points);
            return new VisualMeshData([subMesh], bounds);
        }

        private static Vector3 SpherePoint(Vector3 center, float radius, float phi, float theta)
        {
            float sinPhi = MathF.Sin(phi);
            return center + new Vector3(
                radius * sinPhi * MathF.Cos(theta),
                radius * MathF.Cos(phi),
                radius * sinPhi * MathF.Sin(theta));
        }

        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 color)
        {
            AddTriangle(a, b, c, color);
            AddTriangle(a, c, d, color);
        }

        private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 color)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.LengthSquared() <= 1e-12f)
            {
                return;
            }

            Vector3 normal = Vector3.Normalize(cross);
            uint baseIndex = (uint)(_vertices.Count / VisualMeshData.VertexStrideFloats);

            AppendVertex(a, normal, color);
            AppendVertex(b, normal, color);
            AppendVertex(c, normal, color);

            _indices.Add(baseIndex);
            _indices.Add(baseIndex + 1u);
            _indices.Add(baseIndex + 2u);
        }

        private void AppendVertex(Vector3 pos, Vector3 normal, Vector3 color)
        {
            _vertices.Add(pos.X);
            _vertices.Add(pos.Y);
            _vertices.Add(pos.Z);
            _vertices.Add(normal.X);
            _vertices.Add(normal.Y);
            _vertices.Add(normal.Z);
            _vertices.Add(color.X);
            _vertices.Add(color.Y);
            _vertices.Add(color.Z);
            _points.Add(new Vector3D(pos.X, pos.Y, pos.Z));
        }
    }
}
