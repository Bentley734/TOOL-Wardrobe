using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Atelier;

internal sealed record Part(MeshGeometry3D Mesh, string Name, int Material, string MaterialName,
    byte[]? Texture, string? ImageName, Color Tint, PointCollection[] UV);

/// <summary>Reads the static scene from a glTF 2.0 binary export. No network or package dependencies.</summary>
internal static class MeshReader
{
    internal static List<Part> Load(string path)
    {
        string fullPath = Path.GetFullPath(path);
        using var stream = File.OpenRead(fullPath);
        using var reader = new BinaryReader(stream);
        if (stream.Length < 20 || reader.ReadUInt32() != 0x46546c67 || reader.ReadUInt32() != 2 ||
            reader.ReadUInt32() != stream.Length)
            throw new InvalidDataException("Expected a complete GLB 2.0 file.");

        byte[]? json = null, bin = null;
        while (stream.Position < stream.Length)
        {
            if (stream.Length - stream.Position < 8) throw new InvalidDataException("Incomplete GLB chunk.");
            int size = checked((int)reader.ReadUInt32());
            uint kind = reader.ReadUInt32();
            if (size % 4 != 0 || size > stream.Length - stream.Position)
                throw new InvalidDataException("Invalid GLB chunk length.");
            if (kind == 0x4e4f534a && json == null) json = reader.ReadBytes(size);
            else if (kind == 0x004e4942 && bin == null) bin = reader.ReadBytes(size);
            else stream.Position += size;
        }
        if (json == null) throw new InvalidDataException("Missing GLB scene description.");
        using var doc = JsonDocument.Parse(json);
        return new Scene(doc.RootElement, bin, Path.GetDirectoryName(fullPath)!).Read();
    }

    private static JsonElement Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) ? value : default;
    private static int Num(JsonElement obj, string key, int fallback = 0) =>
        Field(obj, key).TryInt(out int n) ? n : fallback;
    private static bool TryInt(this JsonElement obj, out int n)
    {
        n = 0;
        return obj.ValueKind == JsonValueKind.Number && obj.TryGetInt32(out n);
    }
    private static string? Text(JsonElement obj, string key)
    {
        var token = Field(obj, key);
        return token.ValueKind == JsonValueKind.String ? token.GetString() : null;
    }
    private static double Value(JsonElement array, int index, double fallback = 0) =>
        array.ValueKind == JsonValueKind.Array ? array[index].GetDouble() : fallback;

    private readonly record struct Surface(string Name, byte[]? Image, string? ImageName, Color Tint,
        string UV, Vector Offset, Vector Scale, double Rotation);

    private sealed class Scene
    {
        private readonly JsonElement root;
        private readonly byte[]? bin;
        private readonly string folder;
        private readonly List<Part> parts = new();
        private readonly Dictionary<int, byte[]> buffers = new();
        private readonly Dictionary<int, byte[]?> images = new();
        private readonly Dictionary<int, Surface> materials = new();
        private readonly HashSet<int> branch = new();

        public Scene(JsonElement root, byte[]? bin, string folder)
        {
            this.root = root;
            this.bin = bin;
            this.folder = folder;
        }

        private JsonElement Entry(string key, int index)
        {
            var rows = Field(root, key);
            if (rows.ValueKind != JsonValueKind.Array || index < 0 || index >= rows.GetArrayLength())
                throw new InvalidDataException($"Missing glTF {key} entry {index}.");
            return rows[index];
        }

        private byte[]? Resource(string uri, bool optional)
        {
            if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int i = uri.IndexOf(',');
                if (i < 0 || !uri[..i].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Only base64 data URIs are supported.");
                return Convert.FromBase64String(uri[(i+1)..]);
            }
            string path = Uri.UnescapeDataString(uri).Replace('/', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(path) || path.Contains(':') || path.IndexOf('\0') != -1)
                throw new InvalidDataException("Expected a relative file in the export folder.");
            // A sixng export groups model LODs under models/packs/<name> and shares
            // its PNGs in textures/ttpf. Accept that exact route only for images.
            string boundary = folder;
            var model = new DirectoryInfo(folder);
            var export = model.Parent?.Parent?.Parent;
            if (optional && export != null &&
                (string.Equals(model.Parent?.Name, "packs", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(model.Parent?.Name, "levels", StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(model.Parent?.Parent?.Name, "models", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetDirectoryName(path), Path.Combine("..","..","..","textures","ttpf"),
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
                boundary = export.FullName;
            string full = Path.GetFullPath(path, folder);
            string relative = Path.GetRelativePath(boundary, full);
            if (Path.IsPathRooted(relative) || relative == ".." ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("External file is outside the export folder.");
            // A lexical containment check alone does not cover junctions or symbolic links.
            string current = boundary;
            foreach (string component in relative.Split(Path.DirectorySeparatorChar))
            {
                current = Path.Combine(current, component);
                if (!Directory.Exists(current) && !File.Exists(current))
                {
                    if (optional) return null;
                    throw new FileNotFoundException("Missing glTF resource.", current);
                }
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked glTF resources are not supported.");
            }
            return File.ReadAllBytes(full);
        }

        private byte[] Buffer(int index)
        {
            if (buffers.TryGetValue(index, out var cached)) return cached;
            var definition = Entry("buffers", index);
            string? uri = Text(definition, "uri");
            byte[]? bytes = uri != null ? Resource(uri, false) : index == 0 ? bin : null;
            if (bytes == null || bytes.Length < Num(definition, "byteLength"))
                throw new InvalidDataException("Missing or truncated glTF buffer.");
            buffers[index] = bytes;
            return bytes;
        }

        private ReadOnlySpan<byte> View(int index)
        {
            var view = Entry("bufferViews", index);
            int start = Num(view, "byteOffset"), size = Num(view, "byteLength");
            var data = Buffer(Num(view, "buffer"));
            if (start < 0 || size < 0 || size > data.Length - start)
                throw new InvalidDataException("A glTF buffer view exceeds its buffer.");
            return data.AsSpan(start, size);
        }

        private static int Width(int type) => type switch
        {
            5120 or 5121 => 1,
            5122 or 5123 => 2,
            5125 or 5126 => 4,
            _ => throw new InvalidDataException("Unsupported glTF component type.")
        };

        private static double Component(ReadOnlySpan<byte> data, int type, bool normalized)
        {
            double v = type switch {
                5120 => unchecked((sbyte)data[0]),
                5121 => data[0],
                5122 => BinaryPrimitives.ReadInt16LittleEndian(data),
                5123 => BinaryPrimitives.ReadUInt16LittleEndian(data),
                5125 => BinaryPrimitives.ReadUInt32LittleEndian(data),
                5126 => BinaryPrimitives.ReadSingleLittleEndian(data),
                _ => throw new InvalidDataException("Unsupported glTF component type.")
            };
            if (!double.IsFinite(v)) throw new InvalidDataException("Non-finite glTF coordinate.");
            if (!normalized) return v;
            return type switch {
                5120 => Math.Max(-1,v/127),
                5121 => v/255,
                5122 => Math.Max(-1,v/32767),
                5123 => v/65535,
                _ => v
            };
        }

        private double[] Accessor(int index, int channels)
        {
            var a = Entry("accessors", index);
            if (Text(a, "type") != (channels == 1 ? "SCALAR" : $"VEC{channels}"))
                throw new InvalidDataException("Unexpected glTF accessor shape.");
            int count = Num(a, "count"), type = Num(a, "componentType"), width = Width(type);
            int size = width * channels, view = Num(a, "bufferView", -1);
            bool normalized = Field(a, "normalized").ValueKind == JsonValueKind.True;
            if (count < 0 || (long)count * channels > 64_000_000)
                throw new InvalidDataException("Invalid glTF accessor size.");
            var data = new double[count * channels];
            if (view >= 0)
            {
                var raw = View(view);
                int offset = Num(a, "byteOffset"), stride = Num(Entry("bufferViews",view), "byteStride", size);
                if (offset < 0 || stride < size || offset + (long)(count-1)*stride + size > raw.Length)
                    throw new InvalidDataException("Truncated glTF vertex data.");
                for (int i=0; i<count; i++)
                    for (int c=0; c<channels; c++)
                        data[i*channels+c] = Component(raw[(offset+i*stride+c*width)..], type, normalized);
            }
            var sparse = Field(a, "sparse");
            if (sparse.ValueKind == JsonValueKind.Object)
            {
                var ids = sparse.GetProperty("indices");
                var vals = sparse.GetProperty("values");
                int idType = Num(ids, "componentType"), n = Num(sparse, "count");
                var offsets = View(Num(ids, "bufferView"))[Num(ids, "byteOffset")..];
                var values = View(Num(vals, "bufferView"))[Num(vals, "byteOffset")..];
                if (n < 0 || n > count || n > offsets.Length / Width(idType) || n > values.Length / size)
                    throw new InvalidDataException("Truncated sparse glTF accessor.");
                for (int i=0; i<n; i++)
                {
                    int k = checked((int)Component(offsets[(i*Width(idType))..], idType, false));
                    if ((uint)k >= count) throw new InvalidDataException("Invalid sparse glTF index.");
                    for (int c=0; c<channels; c++)
                        data[k*channels+c] = Component(values[(i*size+c*width)..], type, normalized);
                }
            }
            return data;
        }

        private Surface Material(int index)
        {
            if (materials.TryGetValue(index, out var material)) return material;
            var m = index < 0 ? default : Entry("materials", index);
            var pbr = Field(m,"pbrMetallicRoughness");
            var factor = Field(pbr, "baseColorFactor");
            var tint = Color.FromScRgb((float)Value(factor,3,1),(float)Value(factor,0,1),
                (float)Value(factor,1,1),(float)Value(factor,2,1));
            var map = Field(pbr,"baseColorTexture");
            var transform = Field(Field(map,"extensions"),"KHR_texture_transform");
            var offset = Field(transform,"offset");
            var scale = Field(transform,"scale");
            int uv = Num(transform, "texCoord", Num(map,"texCoord"));
            double angle = Field(transform,"rotation").ValueKind == JsonValueKind.Number
                ? transform.GetProperty("rotation").GetDouble() : 0;
            byte[]? pixels = null;
            string? imageName = null;
            int textureIndex = Num(map, "index", -1);
            if (textureIndex >= 0)
            {
                var texture = Entry("textures",textureIndex);
                int source = Num(texture, "source", -1);
                if (source >= 0)
                {
                    var image = Entry("images",source);
                    string? uri = Text(image,"uri");
                    imageName = Text(image,"name") ??
                        (uri != null && !uri.StartsWith("data:",StringComparison.OrdinalIgnoreCase)
                            ? Uri.UnescapeDataString(uri) : Text(texture,"name"));
                    if (!images.TryGetValue(source, out pixels))
                    {
                        int view = Num(image,"bufferView",-1);
                        pixels = view >= 0 ? View(view).ToArray() : uri == null ? null : Resource(uri,true);
                        images[source] = pixels;
                    }
                }
            }
            string name = Text(m,"name") ?? (index < 0 ? "Default" : $"Material {index}");
            return materials[index] = new Surface(name, pixels, imageName, tint, $"TEXCOORD_{uv}",
                new Vector(Value(offset,0), Value(offset,1)),
                new Vector(Value(scale,0,1), Value(scale,1,1)), angle);
        }

        private static Matrix3D Local(JsonElement node)
        {
            var matrix = Field(node,"matrix");
            if (matrix.ValueKind == JsonValueKind.Array)
            {
                // glTF column-major storage is already in WPF's row-vector constructor order.
                double M(int i) => matrix[i].GetDouble();
                return new Matrix3D(M(0),M(1),M(2),M(3), M(4),M(5),M(6),M(7),
                    M(8),M(9),M(10),M(11), M(12),M(13),M(14),M(15));
            }
            var result = Matrix3D.Identity;
            var s = Field(node, "scale");
            var r = Field(node, "rotation");
            var t = Field(node, "translation");
            result.Scale(new Vector3D(Value(s,0,1), Value(s,1,1), Value(s,2,1)));
            result.Rotate(new Quaternion(Value(r,0),Value(r,1),Value(r,2),Value(r,3,1)));
            result.Translate(new Vector3D(Value(t,0),Value(t,1),Value(t,2)));
            return result;
        }

        private void AddMesh(int index, Matrix3D world, string? nodeName)
        {
            var mesh = Entry("meshes",index);
            string name = Text(mesh,"name") ?? nodeName ?? $"Mesh {index}";
            bool mirror = world.Determinant < 0;
            bool invertible = world.HasInverse;
            var inv = world;
            if (invertible) inv.Invert();

            foreach (var p in mesh.GetProperty("primitives").EnumerateArray())
            {
                int mode = Num(p,"mode",4);
                if (mode < 4 || mode > 6) continue;
                var attributes = p.GetProperty("attributes");
                int pos = Num(attributes,"POSITION",-1);
                if (pos < 0) continue;
                int mat = Num(p,"material",-1);
                var material = Material(mat);
                int normal = Num(attributes,"NORMAL",-1);
                int uv = Num(attributes,material.UV,-1);
                if (uv < 0) uv = Num(attributes,"TEXCOORD_0",-1);

                var coords = Accessor(pos,3);
                var normals = normal >= 0 && invertible ? Accessor(normal,3) : null;
                int count = coords.Length/3;
                // Keep all four raw UV sets for decal placement. The active material
                // may use a different set or apply its own transform for display.
                var sets = new PointCollection[4];
                double[]? tex = null;
                for (int channel=0; channel<sets.Length; channel++)
                {
                    int id = Num(attributes,$"TEXCOORD_{channel}",-1);
                    var set = new PointCollection(id < 0 ? 0 : count);
                    if (id >= 0)
                    {
                        var data = Accessor(id,2);
                        if (data.Length != count*2)
                            throw new InvalidDataException("Mismatched glTF texture coordinates.");
                        for (int i=0; i<count; i++)
                            set.Add(new Point(data[i*2],data[i*2+1]));
                        if (id == uv) tex = data;
                    }
                    set.Freeze();
                    sets[channel] = set;
                }
                if (tex == null && uv >= 0) tex = Accessor(uv,2);
                if ((tex != null && tex.Length != count * 2) ||
                    (normals != null && normals.Length != coords.Length))
                    throw new InvalidDataException("Mismatched glTF vertex attributes.");
                var positions = new Point3DCollection(count);
                var vectors = new Vector3DCollection(count);
                var points = new PointCollection(count);
                double cos = Math.Cos(material.Rotation), sin = Math.Sin(material.Rotation);
                bool recalc = normals == null;
                for (int i=0; i<count; i++)
                {
                    int j = i*3;
                    positions.Add(world.Transform(new Point3D(coords[j],coords[j+1],coords[j+2])));
                    if (normals != null)
                    {
                        // Apply the inverse transpose, excluding translation.
                        double x = normals[j], y = normals[j+1], z = normals[j+2];
                        var v = new Vector3D(inv.M11*x+inv.M12*y+inv.M13*z,
                            inv.M21*x+inv.M22*y+inv.M23*z, inv.M31*x+inv.M32*y+inv.M33*z);
                        if (v.LengthSquared > 0) v.Normalize();
                        else recalc = true;
                        vectors.Add(v);
                    }
                    if (tex != null)
                    {
                        // WPF and glTF both use a top-left UV origin. Preserve out-of-tile coordinates.
                        double u = tex[i*2]*material.Scale.X, v = tex[i*2+1]*material.Scale.Y;
                        points.Add(new Point(material.Offset.X + cos*u - sin*v,
                            material.Offset.Y + sin*u + cos*v));
                    }
                }

                int accessor = Num(p,"indices",-1);
                var elements = accessor >= 0 ? Accessor(accessor,1) : null;
                int n = elements?.Length ?? count;
                int Vertex(int j)
                {
                    int k = elements == null ? j : checked((int)elements[j]);
                    if ((uint)k >= count) throw new InvalidDataException("Invalid glTF triangle index.");
                    return k;
                }
                var indices = new Int32Collection(n);
                void Triangle(int a, int b, int c)
                {
                    if (a == b || b == c || a == c) return;
                    indices.Add(a);
                    indices.Add(mirror ? c : b);
                    indices.Add(mirror ? b : c);
                }
                if (mode == 4)
                {
                    for (int i=0; i+2<n; i+=3)
                        Triangle(Vertex(i),Vertex(i+1),Vertex(i+2));
                }
                else for (int i=2; i<n; i++)
                {
                    if (mode == 6) Triangle(Vertex(0),Vertex(i-1),Vertex(i));
                    else if ((i&1)==0) Triangle(Vertex(i-2),Vertex(i-1),Vertex(i));
                    else Triangle(Vertex(i-1),Vertex(i-2),Vertex(i));
                }
                if (indices.Count == 0) continue;
                if (recalc)
                {
                    var sums = new Vector3D[count];
                    for (int i=0; i<indices.Count; i+=3)
                    {
                        int a=indices[i], b=indices[i+1], c=indices[i+2];
                        var cross = Vector3D.CrossProduct(positions[b]-positions[a], positions[c]-positions[a]);
                        sums[a]+=cross; sums[b]+=cross; sums[c]+=cross;
                    }
                    vectors.Clear();
                    foreach (var sum in sums)
                    {
                        var v = sum;
                        if (v.LengthSquared > 0) v.Normalize();
                        else v = new Vector3D(0,0,1);
                        vectors.Add(v);
                    }
                }

                var geometry = new MeshGeometry3D {
                    Positions = positions, Normals = vectors, TextureCoordinates = points, TriangleIndices = indices
                };
                geometry.Freeze();
                parts.Add(new Part(geometry,name,mat,material.Name,material.Image,material.ImageName,material.Tint,sets));
            }
        }

        private void Traverse(int id, Matrix3D parent)
        {
            if (branch.Count >= 512 || !branch.Add(id))
                throw new InvalidDataException("Cyclic or excessively deep glTF hierarchy.");
            var node = Entry("nodes",id);
            var world = Local(node);
            world.Append(parent);
            int mesh = Num(node,"mesh",-1);
            if (mesh >= 0) AddMesh(mesh,world,Text(node,"name"));
            var children = Field(node,"children");
            if (children.ValueKind == JsonValueKind.Array)
                foreach (var child in children.EnumerateArray()) Traverse(child.GetInt32(),world);
            branch.Remove(id);
        }

        public List<Part> Read()
        {
            var scenes = Field(root,"scenes");
            var nodes = Field(root,"nodes");
            if (scenes.ValueKind == JsonValueKind.Array && scenes.GetArrayLength() > 0)
            {
                var roots = Field(Entry("scenes", Num(root,"scene")),"nodes");
                if (roots.ValueKind == JsonValueKind.Array)
                    foreach (var n in roots.EnumerateArray()) Traverse(n.GetInt32(),Matrix3D.Identity);
            }
            else if (nodes.ValueKind == JsonValueKind.Array && nodes.GetArrayLength() > 0)
            {
                var children = new HashSet<int>();
                foreach (var node in nodes.EnumerateArray())
                {
                    var list = Field(node,"children");
                    if (list.ValueKind == JsonValueKind.Array)
                        foreach (var child in list.EnumerateArray()) children.Add(child.GetInt32());
                }
                for (int i=0; i<nodes.GetArrayLength(); i++)
                    if (!children.Contains(i)) Traverse(i,Matrix3D.Identity);
            }
            else
                for (int i=0; i<root.GetProperty("meshes").GetArrayLength(); i++)
                    AddMesh(i,Matrix3D.Identity,null);

            if (parts.Count == 0) throw new InvalidDataException("No drawable triangles in the GLB scene.");
            return parts;
        }
    }
}
