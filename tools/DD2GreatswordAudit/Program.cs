using System.Numerics;
using ReeLib;
using ReeLib.Mot;
using ReExtractor.Core;
using SharpGLTF.Schema2;

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
static void Near(Vector3 a, Vector3 b, string message) => Check(Vector3.Distance(a,b)<0.00002f,$"{message}: {a} != {b}");
// Explicit binary fixture: two little-endian 16-bit components, scales 2/3,
// XYZ offsets 10/20/30. Distinct offsets expose axis errors and swapped bytes.
static Track Fixture(MotVersion version) {
    var ms=new MemoryStream();using(var w=new BinaryWriter(ms,System.Text.Encoding.UTF8,true)) {
        w.Write(0x47000u | (uint)TrackValueType.Vector3);w.Write(3u);
        w.Write(0u);w.Write(52u);w.Write(20u);
        foreach(var x in new float[]{2,3,10,20,30,0,0,0})w.Write(x);
        foreach(var x in new ushort[]{0,0,0x1234,0xABCD,65535,65535})w.Write(x);
    }
    ms.Position=0;using var h=new FileHandler(ms);var t=new Track(version,TrackValueType.Vector3);
    t.Read(h);t.ReadFrameDataTranslation(h);return t;
}
foreach(var version in new[]{MotVersion.DD2,MotVersion.MHWILDS,MotVersion.MHWILDS_Updated,MotVersion.OniWS,MotVersion.RE9,MotVersion.Pragmata}) {
    var t=Fixture(version);var zx=version is MotVersion.MHWILDS_Updated or MotVersion.Pragmata;
    Near(t.translations![0],new(10,20,30),"First key");
    Near(t.translations[1],zx?new(10+3*0xABCD/65535f,20,30+2*0x1234/65535f):new(10,20+2*0x1234/65535f,30+3*0xABCD/65535f),"Middle key / byte order");
    Near(t.translations[2],zx?new(13,20,32):new(10,22,33),"Last key");
    using var output=new MemoryStream();using var h=new FileHandler(output);
    t.WriteFrameDataTranslation(h);var bytes=output.ToArray();
    Check(Convert.ToHexString(bytes)=="000000003412CDABFFFFFFFF",$"Write roundtrip {version}: {Convert.ToHexString(bytes)}");
    t.ChangeVersion(zx?MotVersion.DD2:MotVersion.Pragmata);
    Check(t.TranslationCompressionType==Vector3Decompression.LoadVector3sFull,"Cross-version fallback must preserve axes");
    Console.WriteLine($"PASS fixture decode/write/version-conversion {version}");
}
if(args.Length<2){Console.WriteLine("Synthetic checks passed. Supply game directory and list path for real-resource checks.");return;}
var pak=new PakService();pak.AddPaksFromGameDir(args[0]);pak.LoadListFile(args[1]);pak.EnumerateFiles();
const string path="natives/stm/animation/ch/ch00/motlist/ch00_005_atk.motlist.1057";
using var s=pak.ReadFile(path);using var ml=new MotlistFile(new FileHandler(s,path));ml.Read();
int affected=0,keys=0;
foreach(var item in ml.Motions) {
    if(item.MotFile is not MotFile m)continue;
    foreach(var c in m.BoneClips) {
        if(c.Translation?.translations is {Length:>0} ts)Check(ts.All(x=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z)),"Invalid translation");
        if(c.Rotation?.rotations is {Length:>0} qs)Check(qs.All(x=>float.IsFinite(x.Length())&&x.Length()>0.99f&&x.Length()<1.01f),"Invalid rotation");
    }
    var root=m.BoneClips.FirstOrDefault(c=>c.ClipHeader.boneName=="root")?.Translation;
    if(root?.TranslationCompressionType!=Vector3Decompression.LoadVector3sZXAxis16Bit)continue;
    affected++;keys+=root.translations!.Length;
    Check(root.translations.All(v=>Math.Abs(v.Y-root.translations[0].Y)<1e-6),"Root height changed");
    using var input=pak.ReadFile(path);
    var preview=ViewportDataLoader.LoadAnimation(input,path,ml.Motions.IndexOf(item),new[]{"root"});
    var actual=preview.NamedTracks["root"].Translations!;
    Check(actual.Length==root.translations.Length,"Preview lost keys");
    for(int i=0;i<actual.Length;i++)Near(actual[i],root.translations[i],"Preview mismatch");
}
Check(affected==46,$"Expected 46 affected roots, got {affected}");
var target=ml.Motions.Single(x=>x.motNumber==3);var mot=(MotFile)target.MotFile;
Check(mot.Header.motName=="ch00_005_atk_NA_normal_short4"&&mot.Header.frameCount==271,"Wrong reproduction motion");
var tr=mot.BoneClips.Single(c=>c.ClipHeader.boneName=="root").Translation!;
Near(tr.translations![0],new(-0.030001038f,0,0),"Source first root position");
Near(tr.translations[^1],new(0.03349779f,0,0.46000215f),"Source final root position");
var mesh=new ViewportMesh{Vertices=[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],Normals=[Vector3.UnitZ,Vector3.UnitZ,Vector3.UnitZ],Uvs=[Vector2.Zero,Vector2.UnitX,Vector2.UnitY],Faces=[(0,1,2)],FaceTexture=[-1],Textures=[],Weights=[[(0,1f)],[(0,1f)],[(0,1f)]],Bones=[new ViewportBone{Name="root",ParentIndex=-1,LocalBind=Matrix4x4.Identity,InverseGlobalBind=Matrix4x4.Identity}],DeformToBone=[0]};
using var exportInput=pak.ReadFile(path);
var outputPath=new AnimationService().ConvertOneToGlbWithAnimation(mesh,exportInput,path,ml.Motions.IndexOf(target),"artifacts/dd2-greatsword-fixed").Single();
var glb=ModelRoot.Load(outputPath);var node=glb.LogicalNodes.Single(n=>n.Name=="root");
for(int i=0;i<tr.translations.Length;i++) {
    var t=tr.translations[i];var expected=t; // GLB keys stay native; the existing FBX pipeline converts the basis.
    Near(node.GetWorldMatrix(glb.LogicalAnimations[0],tr.frameIndexes![i]/60f).Translation,expected,"Export root mismatch");
}
Console.WriteLine($"PASS real DD2 list: {ml.Motions.Count} entries, {affected} corrected roots, {keys} preview keys; finite tracks");
Console.WriteLine($"PASS motion 3: {tr.translations.Length} exported root keys; Y fixed at 0; forward max={tr.translations.Max(t=>t.Z)}; final={tr.translations[^1]}");
Console.WriteLine($"GLB {outputPath}");

