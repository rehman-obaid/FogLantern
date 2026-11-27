using UnityEngine;

namespace FogLantern.SteeringAgent {
public static class SteeringUtils
{
    public static float TimeToCollision(Vector3 relPos,
		Vector3 relVel,
		float combinedRadius
	) {
        float c = Vector3.Dot(relPos, relPos) - 
			combinedRadius * combinedRadius;

        if (c < 0f) return 0f; // Already colliding

        float a = Vector3.Dot(relVel, relVel);
        
		if (a <= 1e-6f) return float.PositiveInfinity;
        
        float b = Vector3.Dot(relPos, relVel);
        
        float discriminant = b * b - a * c;
        
        if (discriminant < 0f) return float.PositiveInfinity;

        float tau = (-b - Mathf.Sqrt(discriminant)) / a;
        
        return (tau >= 0f) ? tau : float.PositiveInfinity;
    }
}}
