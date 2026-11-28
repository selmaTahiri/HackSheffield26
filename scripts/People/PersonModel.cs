using Godot;

/// <summary>
/// Low-poly person built from boxes, with random skin, clothes and hair.
/// Procedural animation: walk / sprint (legs + arms swing, body leans), drinking, sleeping (lying on the back).
/// Every person (NPC, player, impostor) is made by this class, so looks give nothing away.
/// Faces -Z (Godot's forward).
/// </summary>
public partial class PersonModel : Node3D
{
    // Set by PersonBody every frame
    public float Speed;
    public bool Asleep;

    private Node3D _root;
    private Node3D _torso;
    private Node3D _head;
    private Node3D _legL, _legR, _armL, _armR;
    private Label3D _zzz;

    private float _phase;
    private float _sleepBlend;
    private float _drinkTime;
    private float _zzzTime;

    private static readonly Color[] Skins =
    {
        new(0.96f, 0.8f, 0.69f), new(0.87f, 0.68f, 0.53f), new(0.72f, 0.52f, 0.38f),
        new(0.55f, 0.37f, 0.25f), new(0.38f, 0.26f, 0.18f),
    };
    private static readonly Color[] Shirts =
    {
        new(0.8f, 0.15f, 0.15f), new(0.15f, 0.35f, 0.75f), new(0.2f, 0.55f, 0.3f), new(0.9f, 0.75f, 0.2f),
        new(0.55f, 0.25f, 0.6f), new(0.95f, 0.95f, 0.92f), new(0.15f, 0.15f, 0.17f), new(0.95f, 0.5f, 0.2f),
        new(0.3f, 0.7f, 0.8f), new(0.85f, 0.45f, 0.6f),
    };
    private static readonly Color[] Pants =
    {
        new(0.15f, 0.2f, 0.35f), new(0.2f, 0.2f, 0.22f), new(0.45f, 0.38f, 0.28f),
        new(0.3f, 0.32f, 0.28f), new(0.55f, 0.55f, 0.58f),
    };
    private const string FacePath = "res://assets/npc_face_wrap.png";
    private const float HeadRadius = 0.16f;
    private static readonly Color FaceSkinTone = new(0.86f, 0.64f, 0.52f);
    private static StandardMaterial3D _faceMat;
    private static bool _faceLoaded;
    private static ArrayMesh _headMesh;

    /// <summary>
    /// Shared material with the face photo wrapped all around the head (null if the file is missing).
    /// The texture is 2:1: the face sits in the middle (front of the head), curls fill the sides and back.
    /// </summary>
    private static StandardMaterial3D FaceMaterial
    {
        get
        {
            if (!_faceLoaded)
            {
                _faceLoaded = true;
                if (ResourceLoader.Exists(FacePath))
                {
                    _faceMat = new StandardMaterial3D
                    {
                        AlbedoTexture = GD.Load<Texture2D>(FacePath),
                        Roughness = 0.85f,
                        TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
                    };
                }
            }
            return _faceMat;
        }
    }

    /// <summary>Low-poly sphere with flat (faceted) shading, shared by every head.</summary>
    private static ArrayMesh HeadMesh => _headMesh ??= BuildFacetedSphere(HeadRadius, 10, 7);

    /// <summary>
    /// Takes Godot's SphereMesh (whose UVs wrap a 2:1 picture around it, u = 0.5 facing -Z = forward)
    /// and rebuilds it with one normal per triangle, so every facet is visible: a polygonal look.
    /// </summary>
    private static ArrayMesh BuildFacetedSphere(float radius, int segments, int rings)
    {
        var sphere = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = segments, Rings = rings };
        var arrays = sphere.GetMeshArrays();
        Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            int a = indices[t], b = indices[t + 1], c = indices[t + 2];
            Vector3 cross = (verts[b] - verts[a]).Cross(verts[c] - verts[a]);
            if (cross.LengthSquared() < 1e-12f)
                continue; // degenerate triangle at a pole
            Vector3 normal = cross.Normalized();
            if (normal.Dot(verts[a] + verts[b] + verts[c]) < 0f)
                normal = -normal; // always point outward
            foreach (int k in new[] { a, b, c })
            {
                st.SetNormal(normal);
                st.SetUV(uvs[k]);
                st.AddVertex(verts[k]);
            }
        }
        return st.Commit();
    }

    private static Color Pick(RandomNumberGenerator rng, Color[] list) => list[rng.RandiRange(0, list.Length - 1)];

    public void Build(RandomNumberGenerator rng)
    {
        // Everyone wears the same face (assets/npc_face_wrap.png), so the body skin matches its tone
        var faceMat = FaceMaterial;
        var skin = faceMat != null ? MeshUtil.Mat(FaceSkinTone) : MeshUtil.Mat(Pick(rng, Skins));
        var shirt = MeshUtil.Mat(Pick(rng, Shirts));
        var pants = MeshUtil.Mat(Pick(rng, Pants));
        var shoes = MeshUtil.Mat(rng.Randf() < 0.5f ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.9f, 0.9f, 0.9f));
        var dark = MeshUtil.Mat(new Color(0.05f, 0.05f, 0.05f));

        _root = MeshUtil.Pivot(this, Vector3.Zero);

        // Legs (pivot at the hip)
        _legL = MeshUtil.Pivot(_root, new Vector3(-0.11f, 0.9f, 0f));
        MeshUtil.Box(_legL, new Vector3(0.15f, 0.86f, 0.17f), new Vector3(0f, -0.43f, 0f), pants);
        MeshUtil.Box(_legL, new Vector3(0.15f, 0.08f, 0.26f), new Vector3(0f, -0.87f, -0.04f), shoes);
        _legR = MeshUtil.Pivot(_root, new Vector3(0.11f, 0.9f, 0f));
        MeshUtil.Box(_legR, new Vector3(0.15f, 0.86f, 0.17f), new Vector3(0f, -0.43f, 0f), pants);
        MeshUtil.Box(_legR, new Vector3(0.15f, 0.08f, 0.26f), new Vector3(0f, -0.87f, -0.04f), shoes);

        // Torso (pivot at the hips so it can lean forward when sprinting)
        _torso = MeshUtil.Pivot(_root, new Vector3(0f, 0.9f, 0f));
        MeshUtil.Box(_torso, new Vector3(0.42f, 0.14f, 0.22f), new Vector3(0f, 0.04f, 0f), pants);  // belt area
        MeshUtil.Box(_torso, new Vector3(0.44f, 0.56f, 0.24f), new Vector3(0f, 0.38f, 0f), shirt);

        _armL = MeshUtil.Pivot(_torso, new Vector3(-0.29f, 0.62f, 0f));
        MeshUtil.Box(_armL, new Vector3(0.12f, 0.36f, 0.13f), new Vector3(0f, -0.17f, 0f), shirt);
        MeshUtil.Box(_armL, new Vector3(0.1f, 0.3f, 0.11f), new Vector3(0f, -0.5f, 0f), skin);
        _armR = MeshUtil.Pivot(_torso, new Vector3(0.29f, 0.62f, 0f));
        MeshUtil.Box(_armR, new Vector3(0.12f, 0.36f, 0.13f), new Vector3(0f, -0.17f, 0f), shirt);
        MeshUtil.Box(_armR, new Vector3(0.1f, 0.3f, 0.11f), new Vector3(0f, -0.5f, 0f), skin);

        // Head: a polygonal sphere with the face photo wrapped all the way around
        _head = MeshUtil.Pivot(_torso, new Vector3(0f, 0.68f, 0f));
        MeshUtil.Box(_head, new Vector3(0.1f, 0.1f, 0.1f), new Vector3(0f, 0.03f, 0f), skin); // neck
        _head.AddChild(new MeshInstance3D
        {
            Mesh = HeadMesh,
            MaterialOverride = faceMat ?? skin,
            Position = new Vector3(0f, 0.2f, 0f),
        });
        if (faceMat == null)
        {
            MeshUtil.Box(_head, new Vector3(0.04f, 0.04f, 0.02f), new Vector3(-0.06f, 0.22f, -0.15f), dark); // eyes
            MeshUtil.Box(_head, new Vector3(0.04f, 0.04f, 0.02f), new Vector3(0.06f, 0.22f, -0.15f), dark);
        }

        // Floating "Zzz" shown when asleep
        _zzz = new Label3D
        {
            Text = "Z z z",
            FontSize = 64,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(0.75f, 0.85f, 1f),
            OutlineSize = 12,
            Position = new Vector3(0f, 1.0f, 0f),
            Visible = false,
            NoDepthTest = false,
        };
        AddChild(_zzz);

        float height = rng.RandfRange(0.9f, 1.08f);
        Scale = new Vector3(height, height, height);
    }

    /// <summary>Raise the arm to the mouth for a second (drinking a can).</summary>
    public void PlayDrink() => _drinkTime = 1.2f;

    public override void _Process(double delta)
    {
        if (_root == null)
            return;
        float d = (float)delta;

        // Sleeping: lie down on the back
        _sleepBlend = Mathf.MoveToward(_sleepBlend, Asleep ? 1f : 0f, d * 3f);
        float s = Mathf.SmoothStep(0f, 1f, _sleepBlend);
        _root.Rotation = new Vector3(Mathf.Pi / 2f * s, 0f, 0f);
        _root.Position = new Vector3(0f, 0.14f * s, -0.9f * s); // centre the lying body on the spot

        _zzz.Visible = Asleep && _sleepBlend > 0.9f;
        if (_zzz.Visible)
        {
            _zzzTime += d;
            _zzz.Position = new Vector3(0.1f * Mathf.Sin(_zzzTime * 2f), 0.5f + Mathf.PosMod(_zzzTime * 0.4f, 0.6f), 0.8f);
        }

        if (Asleep)
        {
            float k = 1f - Mathf.Exp(-6f * d);
            _legL.Rotation = _legL.Rotation.Lerp(Vector3.Zero, k);
            _legR.Rotation = _legR.Rotation.Lerp(Vector3.Zero, k);
            _armL.Rotation = _armL.Rotation.Lerp(new Vector3(0f, 0f, -0.25f), k);
            _armR.Rotation = _armR.Rotation.Lerp(new Vector3(0f, 0f, 0.25f), k);
            _torso.Rotation = _torso.Rotation.Lerp(Vector3.Zero, k);
            return;
        }

        // Walking / sprinting
        float sprint = Mathf.Clamp((Speed - 2.2f) / 2.5f, 0f, 1f);
        float amp = Mathf.Clamp(Speed / 1.6f, 0f, 1f) * Mathf.Lerp(0.45f, 0.95f, sprint);
        _phase += d * Mathf.Lerp(Speed * 4.2f, Speed * 2.2f + 4f, sprint);
        float swing = Mathf.Sin(_phase) * amp;

        _legL.Rotation = new Vector3(swing, 0f, 0f);
        _legR.Rotation = new Vector3(-swing, 0f, 0f);
        _armL.Rotation = new Vector3(-swing * 0.9f, 0f, 0f);

        _drinkTime -= d;
        _armR.Rotation = _drinkTime > 0f
            ? new Vector3(2.4f, 0f, 0.35f)           // hand to mouth
            : new Vector3(swing * 0.9f, 0f, 0f);

        _torso.Rotation = new Vector3(-0.25f * sprint, 0f, 0f);
        _root.Position = new Vector3(0f, Mathf.Abs(Mathf.Sin(_phase)) * 0.04f * amp, 0f);
    }
}
