using UnityEngine;
using System.Collections.Generic;
namespace Cosmimera.Gear17
{
    [DisallowMultipleComponent]
    public sealed class GearBody : MonoBehaviour
    {
        public Animator rig;
        public CapsuleCollider[] capsules;
        [Range(.6f,1.7f)] public float girth=1;
        [Range(0,31)] public int proxyLayer=2;
        readonly List<CapsuleCollider> owned=new List<CapsuleCollider>(11);
        float unit;
        void Add(HumanBodyBones from,HumanBodyBones to,float radius)
        {
            var a=rig.GetBoneTransform(from);
            var b=rig.GetBoneTransform(to);
            if(!a || !b) return;
            Vector3 end=a.InverseTransformPoint(b.position);
            if(end.sqrMagnitude<1e-7f) return;
            var node=new GameObject("Gear17_"+from);
            node.layer=proxyLayer;
            node.transform.SetParent(a,false);
            node.transform.localPosition=end*.5f;
            node.transform.localRotation=Quaternion.FromToRotation(Vector3.up,end);
            var c=node.AddComponent<CapsuleCollider>();
            c.isTrigger=true;
            c.radius=radius*unit*girth/Mathf.Max(.0001f,Mathf.Abs(a.lossyScale.x));
            c.height=end.magnitude+1.4f*c.radius;
            owned.Add(c);
        }
        public CapsuleCollider[] Resolve()
        {
            if(capsules!=null && capsules.Length>0) return capsules;
            if(!rig) rig=GetComponentInParent<Animator>();
            if(!rig || !rig.isHuman) return new CapsuleCollider[0];
            var hip=rig.GetBoneTransform(HumanBodyBones.Hips);
            var head=rig.GetBoneTransform(HumanBodyBones.Head);
            unit=Mathf.Clamp(Vector3.Distance(hip.position,head.position)/.66f,.25f,4f);
            Add(HumanBodyBones.Hips,HumanBodyBones.Spine,.155f);
            Add(HumanBodyBones.Spine,rig.GetBoneTransform(HumanBodyBones.Neck)?HumanBodyBones.Neck:HumanBodyBones.Head,.157f);
            Add(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,.094f);
            Add(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,.094f);
            Add(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,.067f);
            Add(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,.067f);
            Add(HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,.063f);
            Add(HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,.063f);
            Add(HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,.047f);
            Add(HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,.047f);
            return capsules=owned.ToArray();
        }
        void OnDestroy(){foreach(var c in owned) if(c) Destroy(c.gameObject);}
    }
}
