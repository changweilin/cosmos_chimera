using UnityEngine;
namespace Cosmimera.Gear17
{
    // Add to an empty GameObject in a scratch scene. No external assets required.
    public sealed class GearPreview : MonoBehaviour
    {
        [Range(1,3)] public int stars=3;
        public Material surface;
        GameObject root;
        Transform blocker;
        Mesh mesh;
        GearPanel panel;
        Transform plug,socket;
        void Start()
        {
            root=new GameObject("Gear17_PlayMode");
            root.transform.SetParent(transform,false);
            var body=root.AddComponent<GearBody>();
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Capsule);
            blocker=sphere.transform;
            blocker.SetParent(root.transform,false);
            blocker.localScale=Vector3.one*.36f;
            var capsule=sphere.GetComponent<CapsuleCollider>();
            capsule.isTrigger=true;
            body.capsules=new[]{capsule};
            const int w=17,h=21;
            var v=new Vector3[w*h];var uv=new Vector2[v.Length];
            var bones=new BoneWeight[v.Length];
            var triangles=new int[(w-1)*(h-1)*6];
            int t=0;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int i=y*w+x;
                uv[i]=new Vector2(x/(w-1f),1-y/(h-1f));
                v[i]=new Vector3(uv[i].x-.5f,uv[i].y+.35f,0);
                bones[i].weight0=1;
                if(x==w-1 || y==h-1)continue;
                triangles[t++]=i;triangles[t++]=i+1;triangles[t++]=i+w;
                triangles[t++]=i+1;triangles[t++]=i+w+1;triangles[t++]=i+w;
            }
            mesh=new Mesh{name="Gear17_Drape",vertices=v,uv=uv,triangles=triangles,
                boneWeights=bones,bindposes=new[]{Matrix4x4.identity}};
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            var obj=new GameObject("Silk");
            obj.transform.SetParent(root.transform,false);
            var skin=obj.AddComponent<SkinnedMeshRenderer>();
            skin.rootBone=root.transform;skin.bones=new[]{root.transform};
            skin.sharedMesh=mesh;skin.sharedMaterial=surface?surface:sphere.GetComponent<Renderer>().sharedMaterial;
            skin.updateWhenOffscreen=true;
            panel=obj.AddComponent<GearPanel>();
            panel.stars=stars;panel.body=body;panel.wind=new Vector3(.3f,0,-.4f);
            socket=new GameObject("socket_guard").transform;
            socket.SetParent(root.transform,false);socket.localPosition=Vector3.up*1.42f;
            var part=GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.GetComponent<BoxCollider>().enabled=false;
            part.transform.SetParent(root.transform,false);
            part.transform.localScale=Vector3.one*.09f;
            plug=new GameObject("plug_guard").transform;
            plug.SetParent(part.transform,false);
            plug.localPosition=Vector3.down*.5f;
            plug.localRotation=Quaternion.Euler(0,30,0);
            Debug.Assert(GearFit.Join(root.transform,part.transform,"guard"),"Join failed");
            Update();
        }
        void Update(){
            if(blocker)blocker.localPosition=new Vector3(.14f*Mathf.Sin(Time.time),.7f,.16f+.073f*Mathf.Cos(Time.time*2));
        }
        void LateUpdate(){
            if(!panel || Time.frameCount%60!=0)return;
            Debug.Assert(panel.Ready && panel.ContactCount>0,"Cloth initialization failed");
            Debug.Assert((plug.position-socket.position).sqrMagnitude<1e-8f && Quaternion.Angle(plug.rotation,socket.rotation)<.1f,"Socket drift");
        }
        void OnDestroy(){if(root)Destroy(root);if(mesh)Destroy(mesh);}
    }
}
