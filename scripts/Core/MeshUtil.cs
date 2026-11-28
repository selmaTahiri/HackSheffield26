using Godot;

/// <summary>Small helpers to build low-poly models out of primitive shapes.</summary>
public static class MeshUtil
{
    public static StandardMaterial3D Mat(Color color, float roughness = 0.9f)
    {
        return new StandardMaterial3D { AlbedoColor = color, Roughness = roughness };
    }

    public static StandardMaterial3D Glow(Color color, float energy = 1.5f)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = energy,
        };
    }

    public static MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 position, Material mat)
    {
        var mi = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            Position = position,
        };
        parent.AddChild(mi);
        return mi;
    }

    public static MeshInstance3D Cylinder(Node3D parent, float topRadius, float bottomRadius, float height,
        Vector3 position, Material mat, int segments = 8)
    {
        var mi = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = topRadius,
                BottomRadius = bottomRadius,
                Height = height,
                RadialSegments = segments,
                Rings = 1,
            },
            MaterialOverride = mat,
            Position = position,
        };
        parent.AddChild(mi);
        return mi;
    }

    public static MeshInstance3D Sphere(Node3D parent, float radius, Vector3 position, Material mat)
    {
        var mi = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = mat,
            Position = position,
        };
        parent.AddChild(mi);
        return mi;
    }

    public static Node3D Pivot(Node3D parent, Vector3 position)
    {
        var p = new Node3D { Position = position };
        parent.AddChild(p);
        return p;
    }
}
