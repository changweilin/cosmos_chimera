using UnityEngine;
namespace Cosmimera.Gear17
{
    // Mount on a dedicated, unanimated pivot. The child probe follows the ornament.
    [DefaultExecutionOrder(500)]
    public sealed class GearAttachment : MonoBehaviour
    {
        public Transform host,probe;
        public string socketKey;
        public GearBody body;
        public TextAsset recipe;
        public bool secondaryMotion=true;
        public bool wood;
        [Range(1,3)] public int stars=1;
        [Range(0,7)] public int material=4;
        [Min(.001f)] public float radius=.025f;
        [Min(0)] public float maxCorrection=.065f;
        public Transform viewer;
        public float sleepDistance=18;
        Vector3 rest,last,offset,velocity;
        CapsuleCollider[] colliders;
        bool initialized;
        public bool Limited {get;private set;}
        void Start()
        {
            if(recipe){var r=GearRecipe.Parse(recipe);stars=r.stars;material=r.material;}
            if(host && !GearFit.Join(host,transform,socketKey)){
                Debug.LogWarning("Gear17: incompatible or missing socket "+socketKey,this);
                enabled=false;return;
            }
            if(!transform.parent || (probe && !probe.IsChildOf(transform))){
                Debug.LogWarning("Gear17: mount needs parent and a child probe",this);enabled=false;return;
            }
            if(!body)body=GetComponentInParent<GearBody>();
            if(!viewer && Camera.main)viewer=Camera.main.transform;
            colliders=body?body.Resolve():new CapsuleCollider[0];
            rest=transform.localPosition;
            last=transform.position;
            initialized=true;
        }
        static readonly float[] Rate={12,10,8,7,22,26,30,28,18,23,15,17};
        static readonly float[] Drag={.42f,.55f,.29f,.64f,.34f,.31f,.27f,.23f,.31f,.36f,.26f,.46f};
        public static Vector3 Push(Vector3 point,Vector3 a,Vector3 b,float gap,Vector3 fallback)
        {
            var correction=GearContact.Push(ToPoint(point),ToPoint(a),ToPoint(b),gap,ToPoint(fallback));
            return new Vector3(correction.X,correction.Y,correction.Z);
        }
        static System.Numerics.Vector3 ToPoint(Vector3 v) => new System.Numerics.Vector3(v.x,v.y,v.z);
        void LateUpdate()
        {
            if(!initialized || !transform.parent)return;
            Vector3 target=transform.parent.TransformPoint(rest);
            Vector3 move=target-last;last=target;
            if(move.sqrMagnitude>.25f || (viewer && (target-viewer.position).sqrMagnitude>sleepDistance*sleepDistance)){
                transform.localPosition=rest;velocity=offset=Vector3.zero;return;
            }
            int index=Mathf.Clamp(material,0,7);
            if(wood && index<4)index+=8;
            int grade=Mathf.Clamp(stars,1,3)-1;
            if(secondaryMotion){
                offset-=move*(.55f-.08f*grade);
                float w=Rate[index]*(1-.09f*grade);
                float step=Mathf.Min(Time.deltaTime,.066f);
                int n=Mathf.Max(1,Mathf.CeilToInt(step*90));
                step/=n;
                for(int i=0;i<n;i++){
                    velocity-=(offset*(w*w)+velocity*(2*w*(Drag[index]+grade*.04f)))*step;
                    offset+=velocity*step;
                }
            }else offset=velocity=Vector3.zero;
            Vector3 tip=target+(probe?probe.position-transform.position:Vector3.zero);
            for(int pass=0;pass<2;pass++)foreach(var c in colliders){
                if(!c || !c.enabled || !c.gameObject.activeInHierarchy)continue;
                Transform tr=c.transform;
                Vector3 scale=tr.lossyScale;
                int d=c.direction;
                float r=c.radius*Mathf.Max(Mathf.Abs(scale[(d+1)%3]),Mathf.Abs(scale[(d+2)%3]));
                Vector3 center=tr.TransformPoint(c.center);
                Vector3 half=tr.TransformDirection(d==0?Vector3.right:d==1?Vector3.up:Vector3.forward)
                    *Mathf.Max(0,c.height*.5f*Mathf.Abs(scale[d])-r);
                Vector3 push=Push(tip+offset,center-half,center+half,r+radius,transform.forward);
                if(Vector3.Dot(push,velocity)<0)velocity-=Vector3.Project(velocity,push);
                offset+=push;
            }
            Limited=offset.sqrMagnitude>maxCorrection*maxCorrection;
            if(Limited){offset=Vector3.ClampMagnitude(offset,maxCorrection);velocity=Vector3.zero;}
            transform.position=target+offset;
        }
        void OnDisable(){if(initialized){transform.localPosition=rest;velocity=offset=Vector3.zero;}}
    }
}
