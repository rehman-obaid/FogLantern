namespace FogLantern.Foliage {  
[System.Serializable]
public struct FoliageType
{
	public UnityEngine.Mesh mesh;
	
	[UnityEngine.Header("DebugData")]
	public int count;
}

[System.Serializable]
struct FoliageInstance
{
	public Unity.Mathematics.float3 pos;
};

[System.Serializable]
public struct TypeRanges
{
	public int startIdx;
	public int count;
}}
