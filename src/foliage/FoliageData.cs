namespace FogLantern.Foliage {  
[System.Serializable]
public struct FoliageType
{
	public UnityEngine.Mesh mesh;
}

[System.Serializable]
struct FoliageInstance
{
	public Unity.Mathematics.float3 pos;
};

[System.Serializable]
public struct TypeRanges
{
	public int startIDx;
	public int count;
}

[System.Serializable]
public struct Chunk {
	public int startIDx;
	public int count;
    public UnityEngine.Bounds bounds;
}}
