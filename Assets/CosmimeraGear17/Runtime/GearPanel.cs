using UnityEngine;
using System.Collections.Generic;
namespace Cosmimera.Gear17
{
    [RequireComponent(typeof(SkinnedMeshRenderer)),DisallowMultipleComponent]
    public sealed class GearPanel : MonoBehaviour
    {
        public GearBody body;
        public TextAsset recipe;
        [Range(1,3)] public int stars=1;
        [Range(0,3)] public int textile=2;
        public bool followRecipeFabric=true;
        [Range(.01f,.6f)] public float pinBand=.16f;
        public Vector3 localUp=Vector3.up;
        public Transform viewer;
        public float near=6,far=18;
        [Range(16,512)] public int contactBudget=128;
        public int maxParticles=1600;
        public Vector3 wind;
        Cloth cloth;
        int level=-1;
        float nextCheck;
        bool ready;
        public int ContactCount {get;private set;}
        public bool Ready => ready;
        void Start()
        {
            if(recipe){
                var r=GearRecipe.Parse(recipe);stars=r.stars;
                if(followRecipeFabric && r.material<4) textile=r.material;
            }
            if(!body) body=GetComponentInParent<GearBody>();
            if(!viewer && Camera.main) viewer=Camera.main.transform;
            Bind();
        }
        void Reject(string reason)
        {
            Debug.LogWarning("Gear17: "+reason,this);
            if(cloth) cloth.enabled=false;
            enabled=false;
        }
        void Bind()
        {
            var mesh=GetComponent<SkinnedMeshRenderer>().sharedMesh;
            if(!mesh || mesh.vertexCount>maxParticles || localUp.sqrMagnitude<.00001f){
                Reject("Use a dedicated lightweight textile mesh and valid up axis");return;
            }
            var colliders=body?body.Resolve():null;
            if(colliders==null || colliders.Length==0){Reject("No body capsules");return;}
            cloth=GetComponent<Cloth>();
            if(!cloth) cloth=gameObject.AddComponent<Cloth>();
            cloth.enabled=true;
            var p=cloth.vertices;
            var coefficients=cloth.coefficients;
            if(p.Length<3 || p.Length!=coefficients.Length){Reject("Invalid cloth particle array");return;}
            Vector3 axis=localUp.normalized;
            float lo=float.PositiveInfinity,hi=float.NegativeInfinity;
            for(int i=0;i<p.Length;i++){
                float h=Vector3.Dot(p[i],axis);
                lo=Mathf.Min(lo,h);hi=Mathf.Max(hi,h);
            }
            float length=hi-lo;
            if(length<.0001f){Reject("Zero panel length");return;}
            int m=Mathf.Clamp(textile,0,3),tier=Mathf.Clamp(stars,1,3);
            float gap=Mathf.Clamp(.012f*length,.002f,.009f);
            var ids=new List<uint>(contactBudget);
            int stride=Mathf.Max(1,Mathf.CeilToInt((float)p.Length/contactBudget));
            for(int i=0;i<p.Length;i++){
                float depth=(hi-Vector3.Dot(p[i],axis))/length;
                float mask=Fabric.Mask(depth,Mathf.Clamp(pinBand,.01f,.6f));
                coefficients[i].maxDistance=mask*length*Fabric.Reach(m,tier);
                coefficients[i].collisionSphereDistance=0;
                if(mask<=0 || i%stride!=0 || ids.Count>=contactBudget) continue;
                bool separate=true;
                for(int j=0;j<ids.Count;j++)
                    if((p[i]-p[(int)ids[j]]).sqrMagnitude<gap*gap*1.5f){separate=false;break;}
                if(separate) ids.Add((uint)i);
            }
            ContactCount=ids.Count;
            cloth.coefficients=coefficients;
            cloth.capsuleColliders=colliders;
            cloth.SetSelfAndInterCollisionIndices(ids);
            cloth.selfCollisionDistance=gap;
            cloth.bendingStiffness=Fabric.Stiffness(m,tier);
            cloth.stretchingStiffness=.96f;
            cloth.damping=Fabric.Damping(m,tier);
            cloth.useGravity=true;
            cloth.useTethers=true;
            cloth.worldVelocityScale=.35f;
            cloth.worldAccelerationScale=.18f;
            cloth.externalAcceleration=wind;
            ready=true;
            UpdateLevel();
        }
        void UpdateLevel()
        {
            float d=viewer?(viewer.position-transform.position).sqrMagnitude:0;
            int target=d>far*far?2:d>near*near?1:0;
            if(level==target) return;
            level=target;
            cloth.enabled=target!=2;
            if(target==2) return;
            cloth.clothSolverFrequency=target==0?90f:45f;
            cloth.enableContinuousCollision=target==0;
            cloth.selfCollisionStiffness=target==0?.72f:0;
            cloth.ClearTransformMotion();
        }
        void LateUpdate(){
            if(!ready || Time.time<nextCheck)return;
            nextCheck=Time.time+.2f;
            UpdateLevel();
        }
        void OnDisable(){if(ready&&cloth){cloth.enabled=false;level=-1;}}
        void OnEnable(){if(ready)UpdateLevel();}
    }
}
