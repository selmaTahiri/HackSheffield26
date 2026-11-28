using Godot;
using System.Collections.Generic;

/// <summary>
/// Builds the whole forest in code: sky, fog, sun, ground, grass, pine and leafy trees,
/// bushes (you can hide in them), rocks, fallen logs and invisible walls around the map.
/// Change the densities below to make the forest denser or emptier.
/// </summary>
public static class ForestBuilder
{
    // How many of each per 100 m2 - the totals follow the map size (Game.MapHalfSize)
    public const float TreesPer100m2 = 2.0f;
    public const float BushesPer100m2 = 1.65f;
    public const float RocksPer100m2 = 0.33f;
    public const float LogsPer100m2 = 0.15f;
    public const float GrassPer100m2 = 33f;

    private static int Count(float per100m2, float half) =>
        Mathf.Max(1, Mathf.RoundToInt(per100m2 * (half * 2f) * (half * 2f) / 100f));

    /// <summary>Builds the forest and returns the positions of every tree, bush, rock and log.</summary>
    public static List<Vector3> Build(Node3D root, RandomNumberGenerator rng, float half, List<Vector3> keepClear)
    {
        BuildEnvironment(root);
        BuildGround(root, half);
        BuildGrass(root, rng, half);

        var used = new List<Vector3>(keepClear);
        BuildTrees(root, rng, half, used);
        BuildBushes(root, rng, half, used);
        BuildRocks(root, rng, half, used);
        BuildLogs(root, rng, half, used);
        BuildWalls(root, half);
        return used;
    }

    // ---------------------------------------------------------------- light & atmosphere

    private static void BuildEnvironment(Node3D root)
    {
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.36f, 0.5f, 0.62f),
            SkyHorizonColor = new Color(0.78f, 0.74f, 0.62f),
            GroundHorizonColor = new Color(0.4f, 0.42f, 0.32f),
            GroundBottomColor = new Color(0.15f, 0.17f, 0.12f),
        };

        var env = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.7f,
            TonemapMode = Environment.ToneMapper.Filmic,
            FogEnabled = true,
            FogLightColor = new Color(0.62f, 0.66f, 0.58f),
            FogDensity = 0.022f,
            FogSkyAffect = 0.5f,
            SsaoEnabled = true,
        };
        root.AddChild(new WorldEnvironment { Environment = env });

        var sun = new DirectionalLight3D
        {
            LightColor = new Color(1f, 0.87f, 0.68f),
            LightEnergy = 1.15f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 70f,
            RotationDegrees = new Vector3(-38f, 35f, 0f),
        };
        root.AddChild(sun);
    }

    // ---------------------------------------------------------------- ground

    private static void BuildGround(Node3D root, float half)
    {
        float size = half * 2f + 60f;
        root.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(size, size) },
            MaterialOverride = MeshUtil.Mat(new Color(0.25f, 0.3f, 0.15f), 1f),
        });

        var body = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(size, 1f, size) },
            Position = new Vector3(0f, -0.5f, 0f),
        });
        root.AddChild(body);
    }

    private static void BuildGrass(Node3D root, RandomNumberGenerator rng, float half)
    {
        int grassCount = Count(GrassPer100m2, half);
        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.07f, Height = 0.4f, RadialSegments = 4, Rings = 1 },
            InstanceCount = grassCount,
        };
        for (int i = 0; i < grassCount; i++)
        {
            float s = rng.RandfRange(0.6f, 1.6f);
            var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau))
                .Rotated(Vector3.Right, rng.RandfRange(-0.25f, 0.25f))
                .Scaled(new Vector3(s, s, s));
            var pos = new Vector3(rng.RandfRange(-half, half), 0.18f * s, rng.RandfRange(-half, half));
            multi.SetInstanceTransform(i, new Transform3D(basis, pos));
        }
        root.AddChild(new MultiMeshInstance3D
        {
            Multimesh = multi,
            MaterialOverride = MeshUtil.Mat(new Color(0.3f, 0.42f, 0.17f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    // ---------------------------------------------------------------- trees

    private static void BuildTrees(Node3D root, RandomNumberGenerator rng, float half, List<Vector3> used)
    {
        var bark = MeshUtil.Mat(new Color(0.28f, 0.2f, 0.14f));
        var pineDark = MeshUtil.Mat(new Color(0.11f, 0.24f, 0.14f));
        var pineLight = MeshUtil.Mat(new Color(0.15f, 0.3f, 0.16f));
        var leaves = MeshUtil.Mat(new Color(0.24f, 0.36f, 0.14f));
        var leavesAutumn = MeshUtil.Mat(new Color(0.55f, 0.38f, 0.12f));

        var trunkMesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.3f, Height = 7f, RadialSegments = 7, Rings = 1 };
        var coneMesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 1f, Height = 1f, RadialSegments = 8, Rings = 1 };
        var blobMesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 6 };

        var trees = new Node3D { Name = "Trees" };
        root.AddChild(trees);

        for (int i = 0; i < Count(TreesPer100m2, half); i++)
        {
            if (!TryPlace(rng, half - 2f, used, 3f, out Vector3 pos))
                continue;
            used.Add(pos);

            float scale = rng.RandfRange(0.75f, 1.35f);
            var tree = new StaticBody3D
            {
                CollisionLayer = Layers.World,
                CollisionMask = 0,
                Position = pos,
                Rotation = new Vector3(0f, rng.RandfRange(0f, Mathf.Tau), 0f),
            };
            tree.AddChild(new CollisionShape3D
            {
                Shape = new CylinderShape3D { Radius = 0.32f * scale, Height = 7f * scale },
                Position = new Vector3(0f, 3.5f * scale, 0f),
            });

            tree.AddChild(new MeshInstance3D
            {
                Mesh = trunkMesh,
                MaterialOverride = bark,
                Position = new Vector3(0f, 3.5f * scale, 0f),
                Scale = new Vector3(scale, scale, scale),
            });

            if (rng.Randf() < 0.65f)
            {
                // Pine: stacked cones
                var mat = rng.Randf() < 0.5f ? pineDark : pineLight;
                float[] radii = { 2.4f, 1.9f, 1.4f, 0.9f };
                for (int k = 0; k < radii.Length; k++)
                {
                    tree.AddChild(new MeshInstance3D
                    {
                        Mesh = coneMesh,
                        MaterialOverride = mat,
                        Position = new Vector3(0f, (2.6f + k * 1.35f) * scale, 0f),
                        Scale = new Vector3(radii[k] * scale, 2.6f * scale, radii[k] * scale),
                    });
                }
            }
            else
            {
                // Leafy tree: a few blobs
                var mat = rng.Randf() < 0.25f ? leavesAutumn : leaves;
                for (int k = 0; k < 3; k++)
                {
                    float r = rng.RandfRange(1.4f, 2.1f) * scale;
                    tree.AddChild(new MeshInstance3D
                    {
                        Mesh = blobMesh,
                        MaterialOverride = mat,
                        Position = new Vector3(rng.RandfRange(-0.9f, 0.9f) * scale,
                            rng.RandfRange(5.2f, 6.6f) * scale, rng.RandfRange(-0.9f, 0.9f) * scale),
                        Scale = new Vector3(r, r * 0.85f, r),
                    });
                }
            }
            trees.AddChild(tree);
        }
    }

    // ---------------------------------------------------------------- bushes (block sight only)

    private static void BuildBushes(Node3D root, RandomNumberGenerator rng, float half, List<Vector3> used)
    {
        var mats = new[]
        {
            MeshUtil.Mat(new Color(0.17f, 0.3f, 0.12f)),
            MeshUtil.Mat(new Color(0.22f, 0.34f, 0.13f)),
            MeshUtil.Mat(new Color(0.14f, 0.26f, 0.12f)),
        };
        var blob = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 9, Rings = 5 };
        var bushes = new Node3D { Name = "Bushes" };
        root.AddChild(bushes);

        for (int i = 0; i < Count(BushesPer100m2, half); i++)
        {
            if (!TryPlace(rng, half - 1f, used, 1.6f, out Vector3 pos))
                continue;
            used.Add(pos);

            float r = rng.RandfRange(0.8f, 1.4f);
            // Bushes are on the Foliage layer: people and the hunter walk through them,
            // but they block the AI hunter's line of sight.
            var bush = new StaticBody3D { CollisionLayer = Layers.Foliage, CollisionMask = 0, Position = pos };
            bush.AddChild(new CollisionShape3D
            {
                Shape = new SphereShape3D { Radius = r },
                Position = new Vector3(0f, r * 0.6f, 0f),
            });
            var mat = mats[rng.RandiRange(0, mats.Length - 1)];
            for (int k = 0; k < 3; k++)
            {
                float br = r * rng.RandfRange(0.6f, 0.9f);
                bush.AddChild(new MeshInstance3D
                {
                    Mesh = blob,
                    MaterialOverride = mat,
                    Position = new Vector3(rng.RandfRange(-0.5f, 0.5f) * r, br * 0.7f, rng.RandfRange(-0.5f, 0.5f) * r),
                    Scale = new Vector3(br, br * 0.8f, br),
                });
            }
            bushes.AddChild(bush);
        }
    }

    // ---------------------------------------------------------------- rocks & logs

    private static void BuildRocks(Node3D root, RandomNumberGenerator rng, float half, List<Vector3> used)
    {
        var mat = MeshUtil.Mat(new Color(0.45f, 0.45f, 0.43f));
        var rocks = new Node3D { Name = "Rocks" };
        root.AddChild(rocks);
        for (int i = 0; i < Count(RocksPer100m2, half); i++)
        {
            if (!TryPlace(rng, half - 2f, used, 2f, out Vector3 pos))
                continue;
            used.Add(pos);
            var size = new Vector3(rng.RandfRange(0.8f, 2.4f), rng.RandfRange(0.5f, 1.4f), rng.RandfRange(0.8f, 2.2f));
            var rock = new StaticBody3D
            {
                CollisionLayer = Layers.World,
                CollisionMask = 0,
                Position = pos + Vector3.Up * size.Y * 0.35f,
                Rotation = new Vector3(rng.RandfRange(-0.2f, 0.2f), rng.RandfRange(0f, Mathf.Tau), rng.RandfRange(-0.2f, 0.2f)),
            };
            rock.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            rock.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat });
            rocks.AddChild(rock);
        }
    }

    private static void BuildLogs(Node3D root, RandomNumberGenerator rng, float half, List<Vector3> used)
    {
        var mat = MeshUtil.Mat(new Color(0.33f, 0.24f, 0.16f));
        var logs = new Node3D { Name = "Logs" };
        root.AddChild(logs);
        for (int i = 0; i < Count(LogsPer100m2, half); i++)
        {
            if (!TryPlace(rng, half - 4f, used, 3f, out Vector3 pos))
                continue;
            used.Add(pos);
            float length = rng.RandfRange(3f, 6f);
            var log = new StaticBody3D
            {
                CollisionLayer = Layers.World,
                CollisionMask = 0,
                Position = pos + Vector3.Up * 0.3f,
                Rotation = new Vector3(0f, rng.RandfRange(0f, Mathf.Tau), Mathf.Pi / 2f),
            };
            log.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.3f, Height = length } });
            log.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.32f, Height = length, RadialSegments = 7, Rings = 1 },
                MaterialOverride = mat,
            });
            logs.AddChild(log);
        }
    }

    private static void BuildWalls(Node3D root, float half)
    {
        float thickness = 2f;
        float height = 10f;
        float length = half * 2f + thickness * 2f;
        (Vector3 pos, Vector3 size)[] walls =
        {
            (new Vector3(0f, height / 2f, -half - thickness / 2f), new Vector3(length, height, thickness)),
            (new Vector3(0f, height / 2f, half + thickness / 2f), new Vector3(length, height, thickness)),
            (new Vector3(-half - thickness / 2f, height / 2f, 0f), new Vector3(thickness, height, length)),
            (new Vector3(half + thickness / 2f, height / 2f, 0f), new Vector3(thickness, height, length)),
        };
        foreach (var (pos, size) in walls)
        {
            var wall = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0, Position = pos };
            wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            root.AddChild(wall);
        }
    }

    // ---------------------------------------------------------------- placement

    private static bool TryPlace(RandomNumberGenerator rng, float half, List<Vector3> used, float minDist, out Vector3 pos)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            pos = new Vector3(rng.RandfRange(-half, half), 0f, rng.RandfRange(-half, half));
            bool ok = true;
            foreach (var u in used)
            {
                if (u.DistanceSquaredTo(pos) < minDist * minDist)
                {
                    ok = false;
                    break;
                }
            }
            if (ok)
                return true;
        }
        pos = Vector3.Zero;
        return false;
    }
}
