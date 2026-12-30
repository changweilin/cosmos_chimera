using System;
using System.Numerics;
namespace Cosmimera.Gear17
{
    public static class GearContact
    {
        public static Vector3 Push(Vector3 point,Vector3 a,Vector3 b,float gap,Vector3 fallback)
        {
            Vector3 axis=b-a;
            float len=axis.LengthSquared();
            float t=Math.Max(0,Math.Min(1,Vector3.Dot(point-a,axis)/Math.Max(len,1e-10f)));
            Vector3 delta=point-(a+axis*t);
            float dd=delta.LengthSquared();
            if(dd>=gap*gap)return Vector3.Zero;
            if(dd>1e-12f)return delta*(gap/(float)Math.Sqrt(dd)-1);
            var n=len<1e-10f?fallback:fallback-axis*(Vector3.Dot(fallback,axis)/len);
            if(n.LengthSquared()<1e-8f)n=Vector3.Cross(axis,Vector3.UnitX);
            if(n.LengthSquared()<1e-8f)n=Vector3.Cross(axis,Vector3.UnitY);
            return (n.LengthSquared()<1e-8f?Vector3.UnitZ:Vector3.Normalize(n))*gap;
        }
    }
}
