using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Infrastructure.Assets;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class SharpGltfRoomGeometryLoaderTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"auralizer_glb_{Guid.NewGuid():N}");

    public SharpGltfRoomGeometryLoaderTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void LoadMaterialCatalogReadsExtrasAndPbrColor()
    {
        string materialsPath = Path.Combine(_tempDir, "materials.glb");
        WriteSyntheticMaterialsGlb(materialsPath);

        SharpGltfRoomGeometryLoader loader = new();
        IReadOnlyList<AcousticMaterial> materials = loader.LoadMaterialCatalog(materialsPath);

        AcousticMaterial mat = Assert.Single(materials);
        Assert.Equal(42, mat.CatalogMaterialId);
        Assert.Equal("MAT_042", mat.Name);
        Assert.Equal("#FF8000", mat.ColorHex);
        Assert.Equal(0.25f, mat.Absorption[4], precision: 4);
        Assert.Equal(0.40f, mat.Scattering[4], precision: 4);
    }

    [Fact]
    public void LoadRoomGeometryExtractsSurfacesAreaAndVolume()
    {
        string roomPath = Path.Combine(_tempDir, "test_box.glb");
        WriteSyntheticBoxRoomGlb(roomPath, width: 4f, height: 3f, depth: 5f);

        SharpGltfRoomGeometryLoader loader = new();
        AcousticRoomGeometry geometry = loader.LoadRoomGeometry(roomPath);

        Assert.Equal(99, geometry.CatalogRoomId);
        Assert.Equal("SyntheticHall", geometry.RoomName);
        Assert.Single(geometry.Surfaces);
        Assert.Equal(12, geometry.TotalTriangleCount);
        Assert.Equal(94f, geometry.TotalSurfaceAreaM2, precision: 3);
        Assert.Equal(60f, geometry.ApproximateVolumeM3, precision: 3);
    }

    internal static void WriteSyntheticMaterialsGlb(string path)
    {
        const string json = """
            {
              "asset": { "version": "2.0" },
              "materials": [
                {
                  "name": "MAT_042",
                  "pbrMetallicRoughness": {
                    "baseColorFactor": [1.0, 0.502, 0.0, 1.0],
                    "metallicFactor": 0.0,
                    "roughnessFactor": 0.5
                  },
                  "extras": {
                    "material_id": 42,
                    "absorption_amplitude": [0.0, 0.1, 0.15, 0.2, 0.25, 0.3, 0.35, 0.4, 0.45, 0.0],
                    "scattering_coefficient": [0.0, 0.2, 0.25, 0.3, 0.4, 0.45, 0.5, 0.55, 0.6, 0.0]
                  }
                }
              ]
            }
            """;

        WriteGlb(path, json, []);
    }

    internal static void WriteSyntheticBoxRoomGlb(string path, float width, float height, float depth)
    {
        Vector3[] vertices =
        [
            new(0f, 0f, 0f),
            new(width, 0f, 0f),
            new(width, height, 0f),
            new(0f, height, 0f),
            new(0f, 0f, depth),
            new(width, 0f, depth),
            new(width, height, depth),
            new(0f, height, depth),
        ];

        // Outward-facing CCW triangles for closed box [0..width] x [0..height] x [0..depth]
        ushort[] indices =
        [
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 1, 5, 0, 5, 4,
            3, 7, 6, 3, 6, 2,
            0, 4, 7, 0, 7, 3,
            1, 2, 6, 1, 6, 5,
        ];

        int verticesByteLength = vertices.Length * 12;
        int indicesByteLength = indices.Length * 2;
        byte[] bin = new byte[verticesByteLength + indicesByteLength];

        for (int i = 0; i < vertices.Length; i++)
        {
            int offset = i * 12;
            BinaryPrimitives.WriteSingleLittleEndian(bin.AsSpan(offset, 4), vertices[i].X);
            BinaryPrimitives.WriteSingleLittleEndian(bin.AsSpan(offset + 4, 4), vertices[i].Y);
            BinaryPrimitives.WriteSingleLittleEndian(bin.AsSpan(offset + 8, 4), vertices[i].Z);
        }

        for (int i = 0; i < indices.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bin.AsSpan(verticesByteLength + (i * 2), 2), indices[i]);
        }

        string json = FormattableString.Invariant($$"""
            {
              "asset": { "version": "2.0" },
              "scene": 0,
              "scenes": [{ "nodes": [0, 1] }],
              "nodes": [
                {
                  "name": "room_meta",
                  "extras": {
                    "room_id": 99,
                    "room_name": "SyntheticHall",
                    "coordinate_system": "Y_UP"
                  }
                },
                {
                  "name": "surface_1",
                  "mesh": 0,
                  "extras": {
                    "surface_id": 1,
                    "material_id": 42,
                    "normal": [0.0, 1.0, 0.0]
                  }
                }
              ],
              "meshes": [
                {
                  "primitives": [
                    {
                      "attributes": { "POSITION": 0 },
                      "indices": 1
                    }
                  ]
                }
              ],
              "accessors": [
                {
                  "bufferView": 0,
                  "componentType": 5126,
                  "count": {{vertices.Length}},
                  "type": "VEC3",
                  "min": [0.0, 0.0, 0.0],
                  "max": [{{width}}, {{height}}, {{depth}}]
                },
                {
                  "bufferView": 1,
                  "componentType": 5123,
                  "count": {{indices.Length}},
                  "type": "SCALAR"
                }
              ],
              "bufferViews": [
                { "buffer": 0, "byteOffset": 0, "byteLength": {{verticesByteLength}} },
                { "buffer": 0, "byteOffset": {{verticesByteLength}}, "byteLength": {{indicesByteLength}} }
              ],
              "buffers": [
                { "byteLength": {{bin.Length}} }
              ]
            }
            """);

        WriteGlb(path, json, bin);
    }

    private static void WriteGlb(string path, string json, byte[] bin)
    {
        byte[] jsonRaw = Encoding.UTF8.GetBytes(json);
        int jsonPaddedLen = (jsonRaw.Length + 3) & ~3;
        byte[] jsonChunk = new byte[jsonPaddedLen];
        jsonRaw.CopyTo(jsonChunk, 0);
        for (int i = jsonRaw.Length; i < jsonPaddedLen; i++)
        {
            jsonChunk[i] = 0x20;
        }

        int binPaddedLen = (bin.Length + 3) & ~3;
        byte[] binChunk = new byte[binPaddedLen];
        bin.CopyTo(binChunk, 0);

        int totalLength = 12 + 8 + jsonPaddedLen + (binPaddedLen > 0 ? 8 + binPaddedLen : 0);
        using FileStream fs = File.Create(path);
        using BinaryWriter writer = new(fs);

        writer.Write(0x46546C67u); // glTF
        writer.Write(2u);
        writer.Write((uint)totalLength);

        writer.Write((uint)jsonPaddedLen);
        writer.Write(0x4E4F534Au); // JSON
        writer.Write(jsonChunk);

        if (binPaddedLen > 0)
        {
            writer.Write((uint)binPaddedLen);
            writer.Write(0x004E4942u); // BIN\0
            writer.Write(binChunk);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
