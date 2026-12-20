using System;
using UnityEngine;
namespace UnityEngine
{
    struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public float sqrMagnitude => x*x+y*y+z*z;
    }
    struct Quaternion
    {
        public float x,y,z,w;
        public Quaternion(float x,float y,float z,float w){this.x=x;this.y=y;this.z=z;this.w=w;}
        public static float Dot(Quaternion a, Quaternion b)=>a.x*b.x+a.y*b.y+a.z*b.z+a.w*b.w;
    }
    static class Mathf { public static float Abs(float x)=>Math.Abs(x); }
}
namespace Apocars
{
    internal static partial class GarageCars
    {
        static void Main()
        {
            Need(InductionParts.Count==13 && InductionParts.Contains("turbo_bigbrutus") &&
                InductionParts.Contains("supercharger_8") && !InductionParts.Contains("turbo_cargo"),
                "Unexpected special socket allowance");
            foreach(var model in new[]{"kiri86","Poloska","toyota_chaser_1996"})
            {
                var car=new Entry {model=model,prefab=8509692317415034412L,owner=-1,state="{\"fuel\":23.7}"};
                var part=new Entry {model="wheel_1",prefab=41,owner=0,rotation=new Quaternion(0,0,0,1),
                    position=new Vector3(.001f,-.2f,0),mount=new[]{new Step{name="hinge_wheel_FL",ordinal=1}}};
                var r=new Recipe {format=1,center=new Vector3(.2f,.7f,0),size=new Vector3(2,2,4),entries=new[]{car,part}};
                var round=Read(Encode(r));
                Need(round.entries[0].prefab==car.prefab && round.entries[0].state==car.state &&
                    round.entries[1].mount[0].ordinal==1 && round.entries[1].position.y == -.2f,"Round trip failed");
                part.dynamicBody=true;
                part.model="3.8L V6 165HP 285Nm Gasoline";
                part.mount[0].name="hinge_engine";
                var turbo=new Entry {model="turbo_bigbrutus",owner=1,prefab=52,noBody=true,
                    mount=new[]{new Step{name="socket"}},rotation=new Quaternion(0,0,0,1)};
                r.entries=new[]{car,part,turbo};
                var nested=Read(Encode(r));
                Need(nested.entries[1].dynamicBody,"Lost dynamic body");
                var restored=nested.entries[2];
                Need(restored.owner==1 && restored.noBody && restored.mount[0].name=="socket" &&
                    InductionParts.Contains(restored.model),"Nested turbo lost");
                Console.WriteLine("Passed snapshot: "+model);
            }
            Need(!Usable(new Vector3(1359,8,3196),new Vector3(0,0,0)),"Distant origin included");
            Need(!Usable(new Vector3(float.NaN,0,0),new Vector3(1,1,1)),"NaN included");
            Console.WriteLine("Passed outlier and invalid bounds checks");
        }
    }
}
