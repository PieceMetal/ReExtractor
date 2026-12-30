using System.Numerics;
using ReeLib;
using ReeLib.Mot;
using ReExtractor.Core;
using SharpGLTF.Schema2;

PackedTranslationChecks.Run();
if (args.Length == 0) return;
if (args.Length != 2)
    throw new ArgumentException("Expected extracted game root and GLB output directory");

const string meshPath = "natives/STM/Art/Model/Character/ch00/001/0000/ch00_001_0000.mesh.241111606";
const string path = "natives/STM/Motion/Player/Weapon/Wp00/wp00_00/wp00_00.motlist.992";
Stream Open(string name) => File.OpenRead(Path.Combine(args[0], name));
using var input = Open(path);
using var list = new MotlistFile(new FileHandler(input, path));
if (!list.Read()) throw new InvalidDataException(path);

int index = list.Motions.FindIndex(item => item.motNumber == 8);
if (index < 0 || list.Motions[index].MotFile is not MotFile mot ||
    mot.Header.version != MotVersion.MHWILDS_Updated || mot.Header.frameCount != 620)
    throw new InvalidDataException("Expected the 620-frame Wilds MOT 932 loop");
var root = mot.BoneClips.Single(c => c.ClipHeader.boneName == "root").Translation;
if (root?.Compression != 0x47000 || root.translations is not { Length: 51 })
    throw new InvalidDataException("Unexpected root format");

using var meshInput = Open(meshPath);
var mesh = ViewportDataLoader.LoadMesh(meshInput, meshPath, 0,
    name => File.Exists(Path.Combine(args[0], name)) ? Open(name) : null, false);
using var previewInput = Open(path);
var clip = ViewportDataLoader.LoadAnimation(previewInput, path, index, sceneMeshes: [mesh]);
var track = clip.NamedTracks["root"];
if (clip.FrameCount != 620 || clip.FrameRate != 60 ||
    !track.Translations!.SequenceEqual(root.translations))
    throw new Exception("Preview track changed");

using var exportInput = Open(path);
var glb = new AnimationService().ConvertOneToGlbWithAnimation(mesh, exportInput, path, index, args[1]).Single();
var model = ModelRoot.Load(glb);
var animation = model.LogicalAnimations.Single();
foreach (var name in new[] { "root", "L_Toe", "R_Toe" })
{
    var node = model.LogicalNodes.Single(n => n.Name == name);
    Vector3 Position(float time) => node.GetWorldMatrix(animation, time).Translation;
    var points = Enumerable.Range(0, clip.FrameCount + 1).Select(f => Position(f / 60f)).ToArray();
    var span = points.Aggregate(Vector3.Max) - points.Aggregate(Vector3.Min);
    Console.WriteLine($"{name} XYZ span (cm) {span * 100}");
    if (!float.IsFinite(span.Length()) || Vector3.Distance(points[0], points[^1]) > 0.0001f)
        throw new Exception($"Invalid loop on {name}");
    if (name == "root")
    {
        // Check both horizontal axes to reject zeroing root motion as a fix.
        if (Math.Abs(span.X - 0.116535f) > 0.0001f || Math.Abs(span.Z - 0.129058f) > 0.0001f ||
            points.Any(p => Math.Abs(p.Y) > 0.00001f))
            throw new Exception("Wrong packed root axes");
        for (int i = 0; i < root.translations.Length; i++)
            if (Vector3.Distance(Position(track.TransTimes![i]), root.translations[i]) > 0.00002f)
                throw new Exception($"GLB differs from preview at root key {i}");
    }
    else if (span.X > 0.02f || span.Z > 0.01f)
        throw new Exception($"Unexpected toe drift on {name}");
}
Console.WriteLine("PASS Wilds wp00_00 #8 preview and GLB");
