using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Auralizer.Application.Ports;
using Avalonia.OpenGL;
using Silk.NET.OpenGL;

namespace Auralizer.UI.Rendering;

public sealed record SceneSourceRenderItem(
    Guid PlacementId,
    string CacheKey,
    VisualMeshData Mesh,
    Vector3 Position,
    Vector3 Tint,
    Vector3 Emissive,
    float Scale,
    bool IsSelected,
    float YawRadians = 0f);

public sealed record SceneRenderState(
    Matrix4x4 ViewMatrix,
    Matrix4x4 ProjectionMatrix,
    Vector3 CameraPosition,
    VisualMeshData? RoomMesh,
    long RoomMeshVersion,
    bool RoomTranslucent,
    bool ShowGrid,
    float[] GridLines,
    IReadOnlyList<SceneSourceRenderItem> Sources,
    bool ShowListenerAvatar,
    Vector3 ListenerPosition,
    float ListenerYawRadians,
    float ListenerPitchRadians,
    Vector3? SelectedSourceOrigin,
    GizmoAxis HighlightedGizmoAxis,
    float[]? RoomEdgeLines = null);

/// <summary>
/// Moteur de rendu OpenGL / ANGLE (Silk.NET) affichant maquette visuelle/acoustique, arêtes, grille, instruments, avatar binaural et gizmo XYZ.
/// </summary>
public sealed unsafe class OpenGlSceneRenderer : IDisposable
{
    private GL? _gl;
    private uint _meshProgram;
    private uint _lineProgram;

    private int _uMeshModel;
    private int _uMeshView;
    private int _uMeshProj;
    private int _uMeshTint;
    private int _uMeshEmissive;
    private int _uMeshAlpha;
    private int _uMeshCameraPos;
    private int _uLineView;
    private int _uLineProj;

    private readonly List<GpuSubMesh> _roomGpuMeshes = [];
    private long _uploadedRoomVersion = -1;

    private readonly Dictionary<string, List<GpuSubMesh>> _cachedMeshes = new(StringComparer.Ordinal);
    private List<GpuSubMesh> _avatarGpuMeshes = [];

    private uint _gridVao;
    private uint _gridVbo;
    private int _gridVertexCount;
    private float[]? _lastGridSource;

    private uint _edgeVao;
    private uint _edgeVbo;
    private int _edgeVertexCount;
    private float[]? _lastEdgeSource;

    private uint _gizmoVao;
    private uint _gizmoVbo;
    private bool _isInitialized;
    private bool _disposed;

    public bool IsInitialized => _isInitialized && !_disposed;

    public string? LastShaderError { get; private set; }

    public void Initialize(GlInterface glInterface, GlVersion glVersion)
    {
        ArgumentNullException.ThrowIfNull(glInterface);
        DisposeGpuResources();

        _gl = GL.GetApi(glInterface.GetProcAddress);
        bool isEs = glVersion.Type == GlProfileType.OpenGLES;

        string header = isEs
            ? "#version 300 es\nprecision highp float;\n"
            : "#version 330 core\n";

        string meshVert = header + """
            layout(location = 0) in vec3 aPos;
            layout(location = 1) in vec3 aNormal;
            layout(location = 2) in vec3 aColor;

            uniform mat4 uModel;
            uniform mat4 uView;
            uniform mat4 uProj;

            out vec3 vWorldPos;
            out vec3 vNormal;
            out vec3 vColor;

            void main()
            {
                vec4 worldPos = uModel * vec4(aPos, 1.0);
                vWorldPos = worldPos.xyz;
                vNormal = normalize(mat3(uModel) * aNormal);
                vColor = aColor;
                gl_Position = uProj * uView * worldPos;
            }
            """;

        string meshFrag = header + """
            in vec3 vWorldPos;
            in vec3 vNormal;
            in vec3 vColor;

            uniform vec3 uTint;
            uniform vec3 uEmissive;
            uniform float uAlpha;
            uniform vec3 uCameraPos;

            out vec4 FragColor;

            void main()
            {
                vec3 n = normalize(vNormal);
                if (!gl_FrontFacing)
                {
                    n = -n;
                }

                vec3 l1 = normalize(vec3(0.45, 0.85, 0.35));
                vec3 l2 = normalize(vec3(-0.60, 0.35, -0.72));
                float diff1 = max(dot(n, l1), 0.0);
                float diff2 = max(dot(n, l2), 0.0) * 0.45;
                float hemi = 0.28 + 0.14 * n.y;

                vec3 viewDir = normalize(uCameraPos - vWorldPos);
                vec3 halfDir = normalize(l1 + viewDir);
                float spec = pow(max(dot(n, halfDir), 0.0), 28.0) * 0.22;
                float fresnel = pow(1.0 - max(dot(n, viewDir), 0.0), 3.0);
                float rimStrength = clamp(length(uEmissive) * 2.2, 0.0, 0.45);

                vec3 baseCol = vColor * uTint;
                vec3 lit = baseCol * (hemi + diff1 * 0.72 + diff2) + vec3(spec) + uEmissive + vec3(fresnel * rimStrength);
                FragColor = vec4(clamp(lit, 0.0, 1.0), uAlpha);
            }
            """;

        string lineVert = header + """
            layout(location = 0) in vec3 aPos;
            layout(location = 1) in vec3 aColor;

            uniform mat4 uView;
            uniform mat4 uProj;

            out vec3 vColor;

            void main()
            {
                vColor = aColor;
                gl_Position = uProj * uView * vec4(aPos, 1.0);
            }
            """;

        string lineFrag = header + """
            in vec3 vColor;
            out vec4 FragColor;

            void main()
            {
                FragColor = vec4(vColor, 1.0);
            }
            """;

        _meshProgram = CompileProgram(meshVert, meshFrag);
        _lineProgram = CompileProgram(lineVert, lineFrag);

        _uMeshModel = _gl.GetUniformLocation(_meshProgram, "uModel");
        _uMeshView = _gl.GetUniformLocation(_meshProgram, "uView");
        _uMeshProj = _gl.GetUniformLocation(_meshProgram, "uProj");
        _uMeshTint = _gl.GetUniformLocation(_meshProgram, "uTint");
        _uMeshEmissive = _gl.GetUniformLocation(_meshProgram, "uEmissive");
        _uMeshAlpha = _gl.GetUniformLocation(_meshProgram, "uAlpha");
        _uMeshCameraPos = _gl.GetUniformLocation(_meshProgram, "uCameraPos");

        _uLineView = _gl.GetUniformLocation(_lineProgram, "uView");
        _uLineProj = _gl.GetUniformLocation(_lineProgram, "uProj");

        _avatarGpuMeshes = UploadMesh(ProceduralMeshFactory.CreateListenerAvatarMesh());

        _gridVao = _gl.GenVertexArray();
        _gridVbo = _gl.GenBuffer();
        ConfigureLineBuffer(_gridVao, _gridVbo);

        _edgeVao = _gl.GenVertexArray();
        _edgeVbo = _gl.GenBuffer();
        ConfigureLineBuffer(_edgeVao, _edgeVbo);

        _gizmoVao = _gl.GenVertexArray();
        _gizmoVbo = _gl.GenBuffer();
        ConfigureLineBuffer(_gizmoVao, _gizmoVbo);

        _isInitialized = true;
    }

    public void Render(int framebuffer, int pixelWidth, int pixelHeight, SceneRenderState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!IsInitialized || _gl is null || pixelWidth <= 0 || pixelHeight <= 0)
        {
            return;
        }

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)framebuffer);
        _gl.Viewport(0, 0, (uint)pixelWidth, (uint)pixelHeight);
        _gl.ClearColor(0.08f, 0.09f, 0.12f, 1.0f);
        _gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));

        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.CullFace);
        _gl.Disable(EnableCap.Blend);

        Matrix4x4 view = state.ViewMatrix;
        Matrix4x4 proj = state.ProjectionMatrix;

        if (state.ShowGrid && state.GridLines.Length >= 6)
        {
            DrawGrid(state.GridLines, view, proj);
        }

        SyncRoomMeshIfNeeded(state.RoomMesh, state.RoomMeshVersion);

        _gl.UseProgram(_meshProgram);
        SetMatrix4(_uMeshView, ref view);
        SetMatrix4(_uMeshProj, ref proj);
        _gl.Uniform3(_uMeshCameraPos, state.CameraPosition.X, state.CameraPosition.Y, state.CameraPosition.Z);

        // Sources & Avatar (opaques)
        Matrix4x4 identity = Matrix4x4.Identity;
        foreach (SceneSourceRenderItem source in state.Sources)
        {
            List<GpuSubMesh> gpuMeshes = GetOrUploadCachedMesh(source.CacheKey, source.Mesh);
            Matrix4x4 model = Matrix4x4.CreateScale(source.Scale)
                * Matrix4x4.CreateRotationY(source.YawRadians)
                * Matrix4x4.CreateTranslation(source.Position);
            DrawMeshList(gpuMeshes, ref model, source.Tint, source.Emissive, 1.0f);
        }

        if (state.ShowListenerAvatar)
        {
            Matrix4x4 rot = Matrix4x4.CreateFromYawPitchRoll(state.ListenerYawRadians, state.ListenerPitchRadians, 0f);
            Matrix4x4 avatarModel = rot * Matrix4x4.CreateTranslation(state.ListenerPosition);
            DrawMeshList(_avatarGpuMeshes, ref avatarModel, Vector3.One, new Vector3(0.03f, 0.05f, 0.08f), 1.0f);
        }

        // Salle (.glb) : opaque ou translucide
        bool hasRoomEdges = state.RoomEdgeLines is { Length: >= 6 };
        if (_roomGpuMeshes.Count > 0)
        {
            if (hasRoomEdges)
            {
                _gl.Enable(EnableCap.PolygonOffsetFill);
                _gl.PolygonOffset(1.2f, 1.2f);
            }

            if (state.RoomTranslucent)
            {
                _gl.Enable(EnableCap.Blend);
                _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
                _gl.DepthMask(false);
                DrawMeshList(_roomGpuMeshes, ref identity, Vector3.One, Vector3.Zero, 0.36f);
                _gl.DepthMask(true);
                _gl.Disable(EnableCap.Blend);
            }
            else
            {
                DrawMeshList(_roomGpuMeshes, ref identity, Vector3.One, Vector3.Zero, 1.0f);
            }

            if (hasRoomEdges)
            {
                _gl.Disable(EnableCap.PolygonOffsetFill);
            }
        }

        if (hasRoomEdges)
        {
            DrawRoomEdges(state.RoomEdgeLines!, view, proj);
        }

        // Gizmo XYZ sur source sélectionnée (par-dessus la géométrie)
        if (state.SelectedSourceOrigin is Vector3 gizmoOrigin)
        {
            _gl.Disable(EnableCap.DepthTest);
            float[] gizmoLines = ProceduralMeshFactory.BuildGizmoLines(
                gizmoOrigin,
                1.25f,
                state.HighlightedGizmoAxis);
            DrawLineBuffer(_gizmoVao, _gizmoVbo, gizmoLines, gizmoLines.Length / 6, view, proj, 2.2f);
            _gl.Enable(EnableCap.DepthTest);
        }

        _gl.BindVertexArray(0);
        _gl.UseProgram(0);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeGpuResources();
    }

    private void SyncRoomMeshIfNeeded(VisualMeshData? roomMesh, long version)
    {
        if (_uploadedRoomVersion == version)
        {
            return;
        }

        ReleaseMeshList(_roomGpuMeshes);
        _uploadedRoomVersion = version;

        if (roomMesh is not null)
        {
            _roomGpuMeshes.AddRange(UploadMesh(roomMesh));
        }
    }

    private List<GpuSubMesh> GetOrUploadCachedMesh(string key, VisualMeshData mesh)
    {
        if (_cachedMeshes.TryGetValue(key, out List<GpuSubMesh>? existing))
        {
            return existing;
        }

        List<GpuSubMesh> uploaded = UploadMesh(mesh);
        _cachedMeshes[key] = uploaded;
        return uploaded;
    }

    private List<GpuSubMesh> UploadMesh(VisualMeshData mesh)
    {
        List<GpuSubMesh> result = new(mesh.SubMeshes.Count);
        if (_gl is null)
        {
            return result;
        }

        uint strideBytes = VisualMeshData.VertexStrideFloats * sizeof(float);

        foreach (VisualSubMesh sub in mesh.SubMeshes)
        {
            if (sub.InterleavedVertices.IsEmpty || sub.Indices.IsEmpty)
            {
                continue;
            }

            uint vao = _gl.GenVertexArray();
            uint vbo = _gl.GenBuffer();
            uint ebo = _gl.GenBuffer();

            _gl.BindVertexArray(vao);

            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
            fixed (float* vPtr = sub.InterleavedVertices.Span)
            {
                _gl.BufferData(
                    BufferTargetARB.ArrayBuffer,
                    (nuint)(sub.InterleavedVertices.Length * sizeof(float)),
                    vPtr,
                    BufferUsageARB.StaticDraw);
            }

            _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, ebo);
            fixed (uint* iPtr = sub.Indices.Span)
            {
                _gl.BufferData(
                    BufferTargetARB.ElementArrayBuffer,
                    (nuint)(sub.Indices.Length * sizeof(uint)),
                    iPtr,
                    BufferUsageARB.StaticDraw);
            }

            _gl.EnableVertexAttribArray(0);
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, strideBytes, (void*)0);

            _gl.EnableVertexAttribArray(1);
            _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, strideBytes, (void*)(3 * sizeof(float)));

            _gl.EnableVertexAttribArray(2);
            _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, strideBytes, (void*)(6 * sizeof(float)));

            _gl.BindVertexArray(0);

            result.Add(new GpuSubMesh(vao, vbo, ebo, (uint)sub.Indices.Length));
        }

        return result;
    }

    private void DrawMeshList(
        IReadOnlyList<GpuSubMesh> subMeshes,
        ref Matrix4x4 model,
        Vector3 tint,
        Vector3 emissive,
        float alpha)
    {
        if (_gl is null || subMeshes.Count == 0)
        {
            return;
        }

        SetMatrix4(_uMeshModel, ref model);
        _gl.Uniform3(_uMeshTint, tint.X, tint.Y, tint.Z);
        _gl.Uniform3(_uMeshEmissive, emissive.X, emissive.Y, emissive.Z);
        _gl.Uniform1(_uMeshAlpha, alpha);

        foreach (GpuSubMesh sub in subMeshes)
        {
            _gl.BindVertexArray(sub.Vao);
            _gl.DrawElements(PrimitiveType.Triangles, sub.IndexCount, DrawElementsType.UnsignedInt, (void*)0);
        }
    }

    private void DrawGrid(float[] gridLines, Matrix4x4 view, Matrix4x4 proj)
    {
        if (_gl is null)
        {
            return;
        }

        if (!ReferenceEquals(_lastGridSource, gridLines))
        {
            _lastGridSource = gridLines;
            _gridVertexCount = gridLines.Length / 6;

            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _gridVbo);
            fixed (float* ptr = gridLines)
            {
                _gl.BufferData(
                    BufferTargetARB.ArrayBuffer,
                    (nuint)(gridLines.Length * sizeof(float)),
                    ptr,
                    BufferUsageARB.StaticDraw);
            }
        }

        DrawLineArrayOnly(_gridVao, _gridVertexCount, view, proj, 1.0f);
    }

    private void DrawRoomEdges(float[] edgeLines, Matrix4x4 view, Matrix4x4 proj)
    {
        if (_gl is null)
        {
            return;
        }

        if (!ReferenceEquals(_lastEdgeSource, edgeLines))
        {
            _lastEdgeSource = edgeLines;
            _edgeVertexCount = edgeLines.Length / 6;

            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _edgeVbo);
            fixed (float* ptr = edgeLines)
            {
                _gl.BufferData(
                    BufferTargetARB.ArrayBuffer,
                    (nuint)(edgeLines.Length * sizeof(float)),
                    ptr,
                    BufferUsageARB.StaticDraw);
            }
        }

        DrawLineArrayOnly(_edgeVao, _edgeVertexCount, view, proj, 1.5f);
    }

    private void DrawLineBuffer(
        uint vao,
        uint vbo,
        float[] data,
        int vertexCount,
        Matrix4x4 view,
        Matrix4x4 proj,
        float lineWidth)
    {
        if (_gl is null || vertexCount <= 0)
        {
            return;
        }

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        fixed (float* ptr = data)
        {
            _gl.BufferData(
                BufferTargetARB.ArrayBuffer,
                (nuint)(data.Length * sizeof(float)),
                ptr,
                BufferUsageARB.DynamicDraw);
        }

        DrawLineArrayOnly(vao, vertexCount, view, proj, lineWidth);
    }

    private void DrawLineArrayOnly(uint vao, int vertexCount, Matrix4x4 view, Matrix4x4 proj, float lineWidth)
    {
        if (_gl is null || vertexCount <= 0)
        {
            return;
        }

        _gl.UseProgram(_lineProgram);
        SetMatrix4(_uLineView, ref view);
        SetMatrix4(_uLineProj, ref proj);
        _gl.LineWidth(lineWidth);
        _gl.BindVertexArray(vao);
        _gl.DrawArrays(PrimitiveType.Lines, 0, (uint)vertexCount);
    }

    private void ConfigureLineBuffer(uint vao, uint vbo)
    {
        if (_gl is null)
        {
            return;
        }

        const uint strideBytes = 6 * sizeof(float);
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);

        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, strideBytes, (void*)0);

        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, strideBytes, (void*)(3 * sizeof(float)));

        _gl.BindVertexArray(0);
    }

    private void SetMatrix4(int uniformLocation, ref Matrix4x4 matrix)
    {
        if (_gl is null || uniformLocation < 0)
        {
            return;
        }

        float* ptr = (float*)Unsafe.AsPointer(ref matrix);
        _gl.UniformMatrix4(uniformLocation, 1, false, ptr);
    }

    private uint CompileProgram(string vertexSource, string fragmentSource)
    {
        if (_gl is null)
        {
            return 0;
        }

        uint vs = CompileShader(ShaderType.VertexShader, vertexSource);
        uint fs = CompileShader(ShaderType.FragmentShader, fragmentSource);
        uint program = _gl.CreateProgram();
        _gl.AttachShader(program, vs);
        _gl.AttachShader(program, fs);
        _gl.LinkProgram(program);

        _gl.GetProgram(program, ProgramPropertyARB.LinkStatus, out int linked);
        if (linked == 0)
        {
            string log = _gl.GetProgramInfoLog(program);
            LastShaderError = string.Format(CultureInfo.InvariantCulture, "OpenGL link error: {0}", log);
        }

        _gl.DetachShader(program, vs);
        _gl.DetachShader(program, fs);
        _gl.DeleteShader(vs);
        _gl.DeleteShader(fs);
        return program;
    }

    private uint CompileShader(ShaderType type, string source)
    {
        if (_gl is null)
        {
            return 0;
        }

        uint shader = _gl.CreateShader(type);
        _gl.ShaderSource(shader, source);
        _gl.CompileShader(shader);

        _gl.GetShader(shader, ShaderParameterName.CompileStatus, out int compiled);
        if (compiled == 0)
        {
            string log = _gl.GetShaderInfoLog(shader);
            LastShaderError = string.Format(CultureInfo.InvariantCulture, "{0} compile error: {1}", type, log);
        }

        return shader;
    }

    private void ReleaseMeshList(List<GpuSubMesh> meshes)
    {
        if (_gl is null)
        {
            meshes.Clear();
            return;
        }

        foreach (GpuSubMesh sub in meshes)
        {
            _gl.DeleteVertexArray(sub.Vao);
            _gl.DeleteBuffer(sub.Vbo);
            _gl.DeleteBuffer(sub.Ebo);
        }

        meshes.Clear();
    }

    private void DisposeGpuResources()
    {
        _isInitialized = false;
        if (_gl is null)
        {
            return;
        }

        ReleaseMeshList(_roomGpuMeshes);
        ReleaseMeshList(_avatarGpuMeshes);
        foreach (List<GpuSubMesh> cached in _cachedMeshes.Values)
        {
            ReleaseMeshList(cached);
        }

        _cachedMeshes.Clear();

        if (_gridVao != 0)
        {
            _gl.DeleteVertexArray(_gridVao);
            _gridVao = 0;
        }

        if (_gridVbo != 0)
        {
            _gl.DeleteBuffer(_gridVbo);
            _gridVbo = 0;
        }

        if (_edgeVao != 0)
        {
            _gl.DeleteVertexArray(_edgeVao);
            _edgeVao = 0;
        }

        if (_edgeVbo != 0)
        {
            _gl.DeleteBuffer(_edgeVbo);
            _edgeVbo = 0;
        }

        if (_gizmoVao != 0)
        {
            _gl.DeleteVertexArray(_gizmoVao);
            _gizmoVao = 0;
        }

        if (_gizmoVbo != 0)
        {
            _gl.DeleteBuffer(_gizmoVbo);
            _gizmoVbo = 0;
        }

        if (_meshProgram != 0)
        {
            _gl.DeleteProgram(_meshProgram);
            _meshProgram = 0;
        }

        if (_lineProgram != 0)
        {
            _gl.DeleteProgram(_lineProgram);
            _lineProgram = 0;
        }

        _gl = null;
        _uploadedRoomVersion = -1;
        _lastGridSource = null;
        _lastEdgeSource = null;
        _edgeVertexCount = 0;
    }

    private readonly record struct GpuSubMesh(uint Vao, uint Vbo, uint Ebo, uint IndexCount);
}
