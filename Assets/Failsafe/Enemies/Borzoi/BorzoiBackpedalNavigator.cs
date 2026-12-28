using UnityEngine;
using UnityEngine.AI;

public static class BorzoiBackpedalNavigator
{
    private const float PathBoundaryClearance = 0.25f;
    private static readonly float[] EscapeAngles = { 0f, -35f, 35f, -70f, 70f, -105f, 105f };

    public static bool TryFindDestination(
        NavMeshAgent agent,
        Vector3 threatPosition,
        float desiredDistance,
        float minDistanceGain,
        out Vector3 destination)
    {
        destination = default;
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh || agent.isOnOffMeshLink)
            return false;

        Vector3 origin = agent.nextPosition - Vector3.up * agent.baseOffset;
        Vector3 away = Vector3.ProjectOnPlane(origin - threatPosition, Vector3.up);
        float currentDistance = away.magnitude;
        away = currentDistance > 0.01f ? away / currentDistance : -agent.transform.forward;

        float retreatStep = Mathf.Clamp(desiredDistance - currentDistance, 1.8f, 6f);
        float bestDistance = currentDistance + minDistanceGain;
        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        bool found = false;

        foreach (float angle in EscapeAngles)
        {
            Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * away;
            Vector3 candidate = origin + direction * retreatStep;
            if (NavMesh.Raycast(origin, candidate, out NavMeshHit hit, filter))
            {
                float clearDistance = Vector3.Dot(hit.position - origin, direction) - PathBoundaryClearance;
                if (clearDistance < minDistanceGain)
                    continue;
                candidate = origin + direction * clearDistance;
            }

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit floor, 0.6f, filter))
                continue;

            float distance = Vector3.ProjectOnPlane(floor.position - threatPosition, Vector3.up).magnitude;
            if (distance <= bestDistance || NavMesh.Raycast(origin, floor.position, out _, filter))
                continue;

            bestDistance = distance;
            destination = floor.position;
            found = true;
        }

        return found;
    }
}
