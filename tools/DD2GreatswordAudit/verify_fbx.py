import bpy,sys,json,os
path=sys.argv[sys.argv.index('--')+1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=os.path.abspath(path))
a=next(x for x in bpy.data.objects if x.type=='ARMATURE')
r=a.pose.bones['root']
f=a.animation_data.action.frame_range
points=[]
for i in range(round(f[0]),round(f[1])+1):
 bpy.context.scene.frame_set(i)
 points.append(tuple((a.matrix_world@r.matrix).translation))
result={'frames':len(points),'min':[min(p[i] for p in points) for i in range(3)],'max':[max(p[i] for p in points) for i in range(3)],'first':points[0],'last':points[-1]}
print(json.dumps(result))
assert result['max'][2]-result['min'][2]<1e-4, 'Unexpected vertical root drift'
assert max(result['max'][i]-result['min'][i] for i in (0,1))>0.6, 'Root travel was removed'
print('PASS FBX readback: horizontal travel retained, no vertical drift')
