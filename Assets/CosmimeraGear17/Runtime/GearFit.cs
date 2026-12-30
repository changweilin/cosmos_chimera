using System;
using UnityEngine;
namespace Cosmimera.Gear17
{
    public static class GearFit
    {
        public static Transform Find(Transform root,string id)
        {
            if(!root) return null;
            if(string.Equals(root.name,id,StringComparison.OrdinalIgnoreCase)) return root;
            for(int i=0;i<root.childCount;i++){
                var child=Find(root.GetChild(i),id);
                if(child) return child;
            }
            return null;
        }

        // A missing plug means the authored origin is the plug. Never invent a socket.
        public static bool Snap(Transform part,Transform socket,Transform plug=null)
        {
            if(!part || !socket || socket==part || socket.IsChildOf(part) ||
               (plug && plug!=part && !plug.IsChildOf(part))) return false;
            if(!plug) plug=part;
            var s=socket.lossyScale;
            if(s.x<1e-5f || Mathf.Abs(s.x-s.y)>.001f*s.x || Mathf.Abs(s.x-s.z)>.001f*s.x) return false;
            var parent=part.parent;
            var pos=part.localPosition;
            var rot=part.localRotation;
            var scale=part.localScale;
            part.SetParent(socket,false);
            part.rotation=(socket.rotation*Quaternion.Inverse(plug.rotation))*part.rotation;
            part.position+=socket.position-plug.position;
            if((plug.position-socket.position).sqrMagnitude<1e-8f &&
               Quaternion.Angle(plug.rotation,socket.rotation)<.1f) return true;
            part.SetParent(parent,false);
            part.localPosition=pos;
            part.localRotation=rot;
            part.localScale=scale;
            return false;
        }

        public static bool Join(Transform host,Transform part,string key)
        {
            if(string.IsNullOrWhiteSpace(key)) return false;
            return Snap(part,Find(host,"socket_"+key),Find(part,"plug_"+key));
        }
    }

    [Serializable] public class GearRecipe
    {
        public int stars=1, material;
        public string id;
        public static GearRecipe Parse(TextAsset file)
        {
            var r=file ? JsonUtility.FromJson<GearRecipe>(file.text) : new GearRecipe();
            if(r==null || r.stars<1 || r.stars>3 || r.material<0 || r.material>7)
                throw new ArgumentException("Expected v17 stars 1..3 and material 0..7");
            return r;
        }
    }

    public static class Fabric
    {
        // Restrict these four profiles to tagged textile panels, never a wood or metal shell.
        static readonly float[] Travel={.14f,.19f,.28f,.17f};
        static readonly float[] Bend={.68f,.46f,.18f,.54f};
        static readonly float[] Drag={.34f,.46f,.19f,.52f};
        public static float Reach(int m,int tier) => Travel[m]*(1f-.09f*(tier-1));
        public static float Stiffness(int m,int tier) => Bend[m]+.045f*(tier-1);
        public static float Damping(int m,int tier) => Drag[m]+.04f*(tier-1);
        public static float Mask(float depth,float seam)
        {
            float t=Math.Max(0f,Math.Min(1f,(depth-seam)/(1f-seam)));
            return t*t*(3f-2f*t);
        }
    }
}
