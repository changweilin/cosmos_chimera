using UnityEngine;
namespace Cosmimera.Gear17
{
    // Opt-in only. One rigidly mounted, continuous, textile-only MeshFilter.
    [RequireComponent(typeof(MeshFilter),typeof(MeshRenderer)),DisallowMultipleComponent]
    public sealed class GearStaticPanel : MonoBehaviour
    {
        public GearBody body;
        public TextAsset recipe;
        [Range(0,3)] public int textile=2;
        [Range(1,3)] public int stars=1;
        public Vector3 localUp=Vector3.up;
        public Transform viewer;
        MeshRenderer original;
        bool previous;
        Mesh copy;
        GameObject child;

        bool started;
        void Start()
        {
            original=GetComponent<MeshRenderer>();
            previous=original.enabled;
            var source=GetComponent<MeshFilter>().sharedMesh;
            if(!body) body=GetComponentInParent<GearBody>();
            if(!body || body.Resolve().Length==0 || !source || !source.isReadable ||
                source.vertexCount<3 || source.vertexCount>1600 || !previous){
                Debug.LogWarning("Gear17: kept original panel. Check body, Read/Write, visibility and particle budget.",this);
                return;
            }
            if(recipe)GearRecipe.Parse(recipe);
            copy=Instantiate(source);
            var weights=new BoneWeight[copy.vertexCount];
            for(int i=0;i<weights.Length;i++)weights[i].weight0=1f;
            copy.bindposes=new[]{Matrix4x4.identity};
            copy.boneWeights=weights;
            child=new GameObject("Gear17_Cloth");
            child.layer=gameObject.layer;
            child.transform.SetParent(transform,false);
            var skin=child.AddComponent<SkinnedMeshRenderer>();
            skin.rootBone=transform;
            skin.bones=new[]{transform};
            skin.sharedMesh=copy;
            var materials=original.sharedMaterials;
            skin.sharedMaterials=materials;
            skin.shadowCastingMode=original.shadowCastingMode;
            skin.receiveShadows=original.receiveShadows;
            var bounds=copy.bounds;bounds.Expand(bounds.size.magnitude*.6f);
            skin.localBounds=bounds;
            var block=new MaterialPropertyBlock();
            original.GetPropertyBlock(block);
            if(!block.isEmpty)skin.SetPropertyBlock(block);
            for(int i=0;i<materials.Length;i++){
                original.GetPropertyBlock(block,i);
                if(!block.isEmpty)skin.SetPropertyBlock(block,i);
            }
            var panel=child.AddComponent<GearPanel>();
            panel.body=body;panel.recipe=recipe;panel.textile=textile;panel.stars=stars;
            panel.viewer=viewer;panel.localUp=localUp;
            original.enabled=false;
            started=true;
        }
        void OnDisable(){if(started){if(original)original.enabled=previous;if(child)child.SetActive(false);}}
        void OnEnable(){if(started&&original&&child){original.enabled=false;child.SetActive(true);}}
        void OnDestroy(){if(child)Destroy(child);if(copy)Destroy(copy);}
    }
}
