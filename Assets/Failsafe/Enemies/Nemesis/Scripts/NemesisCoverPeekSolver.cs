using UnityEngine;
using UnityEngine.AI;

namespace Failsafe.Enemies.Nemesis
{
    public readonly struct CoverPeekSpot
    {
        public readonly bool IsValid;
        public readonly bool IsBehindCover;
        public readonly Vector3 StandPosition;
        public readonly Vector3 LookDirection;
        /// <summary>
        /// -1 = lean left around cover corner, +1 = lean right around cover corner, 0 = upright open stalk.
        /// </summary>
        public readonly float PeekLeanSide;
        public readonly float Score;

        public CoverPeekSpot(
            bool isValid,
            bool isBehindCover,
            Vector3 standPosition,
            Vector3 lookDirection,
            float peekLeanSide,
            float score)
        {
            IsValid = isValid;
            IsBehindCover = isBehindCover;
            StandPosition = standPosition;
            LookDirection = lookDirection;
            PeekLeanSide = peekLeanSide;
            Score = score;
        }
    }

    /// <summary>
    /// Evaluates nearby walls, pillars, and corners on NavMesh to find true stealth stalking positions
    /// where Nemesis's body is partially concealed behind cover while her head-camera has an unobstructed
    /// line of sight to the player (never staring into a wall).
    /// </summary>
    public static class NemesisCoverPeekSolver
    {
        private const float MinObstacleHeight = 1.15f;
        private const float MinObstacleThickness = 0.25f;
        private const float HideBodyInwardOffset = 0.55f;
        private const float HeadClearanceRadius = 0.24f;

        // Wall checks run inside the loop over nearby obstacles.
        private static readonly Collider[] WallBuffer = new Collider[64];
        private static readonly RaycastHit[] SightHits = new RaycastHit[32];
        private static readonly Collider[] OverlapBuffer = new Collider[64];
        private static readonly float[] PeekOutSteps = { 0.32f, 0.55f, 0.82f };

        /// <summary>
        /// Checks whether an actual world-space head position (e.g. real Head bone) has an unobstructed,
        /// non-wall-clipped view of the player's eyes with clearance on both sides of the camera lens.
        /// </summary>
        public static bool HasClearWorldHeadSight(
            Vector3 headWorldPos,
            Vector3 playerEyePos,
            LayerMask obstructionMask,
            Transform nemesisRoot,
            Transform playerRoot)
        {
            int mask = obstructionMask.value == 0 ? ~0 : obstructionMask.value;

            Vector3 toPlayer = playerEyePos - headWorldPos;
            float dist = toPlayer.magnitude;
            if (dist < 0.05f)
                return true;

            Vector3 dir = toPlayer / dist;
            if (IsSphereBlockedByWall(headWorldPos, HeadClearanceRadius, mask, nemesisRoot, playerRoot))
                return false;

            // Check center of lens + tiny left/right lens edges (0.12m) so the entire head-camera clears the corner,
            // never leaving the head buried behind the wall edge.
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            right = right.sqrMagnitude > 0.001f ? right.normalized : Vector3.right;

            if (!IsSegmentClear(headWorldPos, playerEyePos, mask, nemesisRoot, playerRoot))
                return false;
            if (!IsSegmentClear(headWorldPos + right * 0.12f, playerEyePos, mask, nemesisRoot, playerRoot))
                return false;
            if (!IsSegmentClear(headWorldPos - right * 0.12f, playerEyePos, mask, nemesisRoot, playerRoot))
                return false;

            return true;
        }

        /// <summary>
        /// Checks whether Nemesis's head camera at a given stand position has a clear, non-wall-clipped view of the player.
        /// Uses ONLY realistic head offset (~0.10m from lean), never an exaggerated offset that leaves the head behind cover.
        /// </summary>
        public static bool HasClearHeadSight(
            Vector3 standPosition,
            Vector3 playerEyePos,
            float headHeight,
            LayerMask obstructionMask,
            Transform nemesisRoot,
            Transform playerRoot,
            float leanSide = 0f)
        {
            Vector3 toPlayerFlat = playerEyePos - standPosition;
            toPlayerFlat.y = 0f;
            if (toPlayerFlat.sqrMagnitude < 0.01f)
                return true;

            Vector3 forward = toPlayerFlat.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            // Realistic head shift at 20 deg upper-torso lean is ~0.12m, never 0.44m.
            Vector3 headPos = standPosition + Vector3.up * headHeight + right * (leanSide * 0.10f);

            return HasClearWorldHeadSight(headPos, playerEyePos, obstructionMask, nemesisRoot, playerRoot);
        }

        public static bool TryFindCoverPeekSpot(
            Vector3 currentNemesisPos,
            Vector3 playerPos,
            Vector3 playerForward,
            Vector3 playerEyePos,
            NemesisConfig config,
            Transform nemesisRoot,
            Transform playerRoot,
            bool useNavMesh,
            Vector3? avoidPreviousSpot,
            out CoverPeekSpot bestSpot,
            NavMeshPath path = null)
        {
            bestSpot = default;
            if (config == null)
                return false;

            Vector3 flatForward = playerForward;
            flatForward.y = 0f;
            flatForward = flatForward.sqrMagnitude > 0.001f ? flatForward.normalized : Vector3.forward;

            int mask = config.ObstructionMask.value == 0 ? ~0 : config.ObstructionMask.value;

            // Search centered horizontally at playerPos but on Nemesis's own floor height first
            // so when the player climbs to a 2nd floor / balcony, Nemesis finds cover vantage points
            // on her OWN floor to observe upward instead of foolishly rushing up stairs to the player.
            Vector3 floorAnchoredSearchOrigin = new Vector3(playerPos.x, currentNemesisPos.y, playerPos.z);
            int hitCount = Physics.OverlapSphereNonAlloc(
                floorAnchoredSearchOrigin,
                config.CoverSearchRadius,
                OverlapBuffer,
                mask,
                QueryTriggerInteraction.Ignore);

            float bestScore = float.NegativeInfinity;
            bool foundCover = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null)
                    continue;
                if (nemesisRoot != null && col.transform.IsChildOf(nemesisRoot))
                    continue;
                if (playerRoot != null && col.transform.IsChildOf(playerRoot))
                    continue;

                Bounds b = col.bounds;
                // Skip floors, tiny debris, or massive perimeter shells wider than search diameter
                if (b.size.y < MinObstacleHeight || b.size.x < MinObstacleThickness || b.size.z < MinObstacleThickness)
                    continue;
                if (b.size.x > 35f && b.size.z > 35f)
                    continue;

                // Pick the floor height where this obstacle actually stands (prefers Nemesis's floor when spanning both)
                float obstacleGroundY = (b.min.y <= currentNemesisPos.y + 0.6f && b.max.y >= currentNemesisPos.y + MinObstacleHeight)
                    ? currentNemesisPos.y
                    : b.min.y;

                if (b.max.y < obstacleGroundY + 0.9f)
                    continue;

                EvaluateObstacleCorners(
                    b,
                    obstacleGroundY,
                    currentNemesisPos,
                    playerPos,
                    flatForward,
                    playerEyePos,
                    config,
                    mask,
                    nemesisRoot,
                    playerRoot,
                    useNavMesh,
                    avoidPreviousSpot,
                    path,
                    ref bestScore,
                    ref bestSpot,
                    ref foundCover);
            }

            if (foundCover)
                return true;

            // Fallback when player stands in a completely open area without nearby pillars/corners:
            // pick an unobstructed flanking/rear observation point safely outside CoverMinPlayerDistance.
            return TryFindOpenFlankSpot(
                currentNemesisPos,
                playerPos,
                flatForward,
                playerEyePos,
                config,
                mask,
                nemesisRoot,
                playerRoot,
                useNavMesh,
                path,
                out bestSpot);
        }

        private static void EvaluateObstacleCorners(
            Bounds b,
            float baseY,
            Vector3 currentNemesisPos,
            Vector3 playerPos,
            Vector3 playerForward,
            Vector3 playerEyePos,
            NemesisConfig config,
            int obstructionMask,
            Transform nemesisRoot,
            Transform playerRoot,
            bool useNavMesh,
            Vector3? avoidPreviousSpot,
            NavMeshPath path,
            ref float bestScore,
            ref CoverPeekSpot bestSpot,
            ref bool foundCover)
        {
            Vector3 min = b.min;
            Vector3 max = b.max;

            Vector3[] corners =
            {
                new Vector3(min.x, baseY, min.z),
                new Vector3(min.x, baseY, max.z),
                new Vector3(max.x, baseY, min.z),
                new Vector3(max.x, baseY, max.z)
            };

            Vector3 center = new Vector3(b.center.x, baseY, b.center.z);

            for (int c = 0; c < corners.Length; c++)
            {
                Vector3 corner = corners[c];
                Vector3 toCornerFromPlayer = corner - playerPos;
                toCornerFromPlayer.y = 0f;
                float cornerDist = toCornerFromPlayer.magnitude;
                if (cornerDist < config.CoverMinPlayerDistance * 0.75f || cornerDist > config.CoverMaxPlayerDistance)
                    continue;

                Vector3 awayFromPlayer = toCornerFromPlayer / Mathf.Max(0.01f, cornerDist);
                Vector3 toPlayerFromCorner = -awayFromPlayer;
                Vector3 cornerRight = Vector3.Cross(Vector3.up, toPlayerFromCorner).normalized;

                // Determine which side of the corner is open air vs wall mass
                Vector3 toWallCenter = center - corner;
                toWallCenter.y = 0f;
                float leanSide = Vector3.Dot(cornerRight, toWallCenter) >= 0f ? -1f : 1f;
                Vector3 peekOutDir = cornerRight * leanSide;

                // Try stepping progressively out from the wall edge until the ACTUAL head camera fully clears the corner
                // while the back shoulder / body side remains concealed behind the wall.
                for (int stepIdx = 0; stepIdx < PeekOutSteps.Length; stepIdx++)
                {
                    float sideStep = PeekOutSteps[stepIdx];
                    Vector3 candidate = corner + peekOutDir * sideStep + awayFromPlayer * 0.65f;

                    if (useNavMesh)
                    {
                        if (!NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 0.85f, NavMesh.AllAreas))
                            continue;
                        candidate = navHit.position;
                    }

                    float distToPlayer = HorizontalDistance(candidate, playerPos);
                    if (distToPlayer < config.CoverMinPlayerDistance || distToPlayer > config.CoverMaxPlayerDistance)
                        continue;

                    // Never pick a corner whose path cuts right past/through the player's personal space!
                    if (!IsApproachPathSafeFromPlayer(currentNemesisPos, candidate, playerPos, config.CoverMinPlayerDistance))
                        continue;

                    Vector3 toPlayer = playerPos - candidate;
                    toPlayer.y = 0f;
                    if (toPlayer.sqrMagnitude < 0.01f)
                        continue;

                    Vector3 lookDir = toPlayer.normalized;
                    Vector3 right = Vector3.Cross(Vector3.up, lookDir).normalized;

                    // Check 1: Body-hide side (opposite the peek side) IS occluded by the wall -> real cover!
                    Vector3 hideBodyPos = candidate + right * (-leanSide * HideBodyInwardOffset) + Vector3.up * 1.15f;
                    bool hasCoverBehindWall = !IsSegmentClear(hideBodyPos, playerEyePos, obstructionMask, nemesisRoot, playerRoot);
                    if (!hasCoverBehindWall)
                        continue;

                    // Check 2: ACTUAL head camera position (with realistic 0.10m lean + lens clearance) has 100% clear sight!
                    Vector3 actualHeadPos = candidate + Vector3.up * config.HeadEyeHeight + right * (leanSide * 0.10f);
                    if (!HasClearWorldHeadSight(actualHeadPos, playerEyePos, obstructionMask, nemesisRoot, playerRoot))
                        continue;

                    // Check 3: Upper chest / optical lens line is also clear so the player can genuinely spot the peeking head!
                    Vector3 upperChestPos = candidate + Vector3.up * 1.58f + right * (leanSide * 0.08f);
                    if (!IsSegmentClear(upperChestPos, playerEyePos, obstructionMask, nemesisRoot, playerRoot))
                        continue;

                    // Check 4: At least 1.1m of clear air straight ahead of the head camera
                    if (!IsSegmentClear(actualHeadPos, actualHeadPos + lookDir * 1.1f, obstructionMask, nemesisRoot, playerRoot))
                        continue;

                    // Score spot: ideal stalk distance + peripheral/behind-player angle + tightest valid peek + variety
                    float idealDist = config.PreferredStalkDistance;
                    float distScore = 10f - Mathf.Abs(distToPlayer - idealDist);

                    float facingDot = Vector3.Dot(playerForward, (candidate - playerPos).normalized);
                    float stealthAngleScore = facingDot < 0.25f ? 6f : (facingDot < 0.72f ? 3f : -3f);

                    float travelDist = Vector3.Distance(currentNemesisPos, candidate);
                    float travelScore = -travelDist * 0.22f;

                    float tightnessBonus = (PeekOutSteps.Length - stepIdx) * 0.6f;

                    float varietyPenalty = 0f;
                    if (avoidPreviousSpot.HasValue && HorizontalDistance(candidate, avoidPreviousSpot.Value) < 3.0f)
                        varietyPenalty = -8f;

                    // Strongly prefer staying on Nemesis's current floor to watch the player across floors (e.g. from 1st floor up to 2nd floor)
                    float verticalDeltaFromNemesis = Mathf.Abs(candidate.y - currentNemesisPos.y);
                    float floorPreference = verticalDeltaFromNemesis <= 1.2f ? 6f : -12f;

                    float totalScore = distScore + stealthAngleScore + travelScore + tightnessBonus + varietyPenalty + floorPreference;
                    if (totalScore > bestScore && HasCompletePath(currentNemesisPos, candidate, path))
                    {
                        bestScore = totalScore;
                        bestSpot = new CoverPeekSpot(true, true, candidate, lookDir, leanSide, totalScore);
                        foundCover = true;
                    }

                    // Tightest valid step for this corner found; no need to step further out into open ground
                    break;
                }
            }
        }

        private static bool TryFindOpenFlankSpot(
            Vector3 currentNemesisPos,
            Vector3 playerPos,
            Vector3 playerForward,
            Vector3 playerEyePos,
            NemesisConfig config,
            int obstructionMask,
            Transform nemesisRoot,
            Transform playerRoot,
            bool useNavMesh,
            NavMeshPath path,
            out CoverPeekSpot spot)
        {
            spot = default;
            float dist = Mathf.Max(config.PreferredStalkDistance, config.CoverMinPlayerDistance + 1.5f);

            // Prefer retreating/flanking on the SAME side of the player Nemesis is already on, never running past the player.
            Vector3 awayDir = currentNemesisPos - playerPos;
            awayDir.y = 0f;
            Vector3 anchorDir = awayDir.sqrMagnitude > 0.25f ? awayDir.normalized : -playerForward;

            float[] yawAngles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f, 180f };
            for (int i = 0; i < yawAngles.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, yawAngles[i], 0f) * anchorDir;
                // Keep observation point on Nemesis's own floor height (great when player is on a balcony / 2nd floor)
                Vector3 candidate = new Vector3(playerPos.x + dir.x * dist, currentNemesisPos.y, playerPos.z + dir.z * dist);

                if (useNavMesh)
                {
                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                        continue;
                    candidate = hit.position;
                }

                if (HorizontalDistance(candidate, playerPos) < config.CoverMinPlayerDistance)
                    continue;

                if (!IsApproachPathSafeFromPlayer(currentNemesisPos, candidate, playerPos, config.CoverMinPlayerDistance))
                    continue;

                if (!HasClearHeadSight(candidate, playerEyePos, config.HeadEyeHeight, obstructionMask, nemesisRoot, playerRoot))
                    continue;

                if (!HasCompletePath(currentNemesisPos, candidate, path))
                    continue;

                Vector3 lookDir = playerPos - candidate;
                lookDir.y = 0f;
                lookDir = lookDir.sqrMagnitude > 0.001f ? lookDir.normalized : -dir;
                spot = new CoverPeekSpot(true, false, candidate, lookDir, 0f, 0f);
                return true;
            }

            return false;
        }

        private static bool IsApproachPathSafeFromPlayer(
            Vector3 startPos,
            Vector3 endPos,
            Vector3 playerPos,
            float minPlayerDistance)
        {
            float safeCorridor = minPlayerDistance * 0.78f;
            float startDist = HorizontalDistance(startPos, playerPos);

            if (startDist < safeCorridor)
            {
                // Already too close to player -> only allow retreating away, never crossing closer toward player.
                Vector3 moveDir = endPos - startPos;
                moveDir.y = 0f;
                Vector3 awayFromPlayer = startPos - playerPos;
                awayFromPlayer.y = 0f;
                if (moveDir.sqrMagnitude > 0.01f && awayFromPlayer.sqrMagnitude > 0.01f)
                {
                    if (Vector3.Dot(moveDir.normalized, awayFromPlayer.normalized) < -0.15f)
                        return false;
                }

                return HorizontalDistance(endPos, playerPos) >= minPlayerDistance;
            }

            // Ensure the straight XZ transit segment from startPos to endPos stays outside safeCorridor around player.
            float closestDist = DistancePointToSegmentXZ(playerPos, startPos, endPos);
            return closestDist >= safeCorridor;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float DistancePointToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 pa = new Vector2(p.x - a.x, p.z - a.z);
            Vector2 ba = new Vector2(b.x - a.x, b.z - a.z);
            float baLenSq = Vector2.Dot(ba, ba);
            if (baLenSq < 0.0001f)
                return pa.magnitude;

            float t = Mathf.Clamp01(Vector2.Dot(pa, ba) / baLenSq);
            return (pa - ba * t).magnitude;
        }

        // A spawn search has no starting agent. Only a moving stalker needs a connected route.
        internal static bool HasCompletePath(Vector3 from, Vector3 to, NavMeshPath path)
        {
            return path == null || (NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) &&
                                    path.status == NavMeshPathStatus.PathComplete);
        }

        internal static bool IsSegmentClear(
            Vector3 from,
            Vector3 to,
            int mask,
            Transform nemesisRoot,
            Transform playerRoot)
        {
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 0.01f)
                return true;

            if (mask == 0) return true;
            var hits = SightHits;
            int count = Physics.RaycastNonAlloc(from, delta / dist, hits, dist, mask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(from, delta / dist, dist, mask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                Transform t = hits[i].transform;
                if (t == null)
                    continue;
                if (nemesisRoot != null && t.IsChildOf(nemesisRoot))
                    continue;
                if (playerRoot != null && t.IsChildOf(playerRoot))
                    continue;

                return false;
            }

            return true;
        }

        private static bool IsSphereBlockedByWall(
            Vector3 center,
            float radius,
            int mask,
            Transform nemesisRoot,
            Transform playerRoot)
        {
            int count = Physics.OverlapSphereNonAlloc(center, radius, WallBuffer, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = WallBuffer[i];
                if (col == null)
                    continue;
                if (nemesisRoot != null && col.transform.IsChildOf(nemesisRoot))
                    continue;
                if (playerRoot != null && col.transform.IsChildOf(playerRoot))
                    continue;

                return true;
            }

            return false;
        }
    }
}
