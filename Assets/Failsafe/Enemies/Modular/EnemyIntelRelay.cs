using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Failsafe.Enemies.Modular
{
    /// <summary>
    /// Implemented by enemies (or custom AI agents) that can calmly receive relayed player coordinates
    /// without automatically triggering alert/chase until their own sensors detect the player.
    /// </summary>
    public interface IEnemyIntelReceiver
    {
        bool CanAcceptIntelOrder { get; }
        Vector3 IntelReceiverPosition { get; }
        NavMeshAgent IntelNavMeshAgent { get; }
        bool TryReceiveIntelPosition(Vector3 worldPosition, object source = null);
    }

    /// <summary>
    /// Universal silent coordinate relay usable by Nemesis, security cameras, sensors,
    /// triggers, other robots, or QA debug tools.
    /// Dispatches exact world coordinates to nearest available receivers without creating noise
    /// or spiking AwarenessMeter.
    /// </summary>
    public static class EnemyIntelRelay
    {
        private const float NavMeshSampleRadius = 2.5f;

        private readonly struct Candidate : IComparable<Candidate>
        {
            public readonly IEnemyIntelReceiver Receiver;
            public readonly float SqrDistance;

            public Candidate(IEnemyIntelReceiver receiver, float sqrDistance)
            {
                Receiver = receiver;
                SqrDistance = sqrDistance;
            }

            public int CompareTo(Candidate other) => SqrDistance.CompareTo(other.SqrDistance);
        }

        private static readonly List<IEnemyIntelReceiver> Receivers = new List<IEnemyIntelReceiver>();
        private static readonly List<Candidate> CandidatesBuffer = new List<Candidate>();
        private static NavMeshPath _sharedPath;

        public static IReadOnlyList<IEnemyIntelReceiver> ActiveReceivers => Receivers;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Receivers.Clear();
            CandidatesBuffer.Clear();
            _sharedPath = null;
        }

        public static void Register(IEnemyIntelReceiver receiver)
        {
            if (receiver != null && !Receivers.Contains(receiver))
                Receivers.Add(receiver);
        }

        public static void Unregister(IEnemyIntelReceiver receiver)
        {
            if (receiver != null)
                Receivers.Remove(receiver);
        }

        public static void ClearForTests()
        {
            Receivers.Clear();
            CandidatesBuffer.Clear();
        }

        /// <summary>
        /// Relays exact world coordinates directly to the nearest available receiver(s) without raising alarm.
        /// </summary>
        /// <param name="worldPosition">Target world coordinates to calmly investigate.</param>
        /// <param name="maxRange">Maximum search radius (meters). Values &lt;= 0 mean unlimited range.</param>
        /// <param name="maxRecipients">Maximum number of nearest eligible robots to notify (default 1).</param>
        /// <param name="requireNavMeshPath">If true, verifies a complete NavMesh path to the target before notifying.</param>
        /// <param name="source">Optional sender object (excluded if it also implements IEnemyIntelReceiver).</param>
        /// <param name="notifiedRecipients">Optional output list populated with every notified receiver.</param>
        /// <returns>Number of receivers that accepted the coordinate order.</returns>
        public static int DispatchPlayerPosition(
            Vector3 worldPosition,
            float maxRange = 45f,
            int maxRecipients = 1,
            bool requireNavMeshPath = true,
            object source = null,
            List<IEnemyIntelReceiver> notifiedRecipients = null)
        {
            notifiedRecipients?.Clear();
            if (maxRecipients <= 0 || Receivers.Count == 0)
                return 0;

            float maxRangeSqr = maxRange > 0f ? maxRange * maxRange : float.PositiveInfinity;
            CandidatesBuffer.Clear();

            for (int i = Receivers.Count - 1; i >= 0; i--)
            {
                IEnemyIntelReceiver receiver = Receivers[i];
                if (IsDestroyedUnityObject(receiver))
                {
                    Receivers.RemoveAt(i);
                    continue;
                }

                if (ReferenceEquals(receiver, source))
                    continue;

                if (!receiver.CanAcceptIntelOrder)
                    continue;

                float sqrDist = (receiver.IntelReceiverPosition - worldPosition).sqrMagnitude;
                if (sqrDist > maxRangeSqr)
                    continue;

                CandidatesBuffer.Add(new Candidate(receiver, sqrDist));
            }

            if (CandidatesBuffer.Count == 0)
                return 0;

            CandidatesBuffer.Sort();

            int dispatched = 0;
            for (int i = 0; i < CandidatesBuffer.Count && dispatched < maxRecipients; i++)
            {
                IEnemyIntelReceiver candidate = CandidatesBuffer[i].Receiver;
                Vector3 destination = worldPosition;

                if (requireNavMeshPath && !TryValidateNavMeshReachable(candidate, worldPosition, out destination))
                    continue;

                if (candidate.TryReceiveIntelPosition(destination, source))
                {
                    dispatched++;
                    notifiedRecipients?.Add(candidate);
                }
            }

            return dispatched;
        }

        /// <summary>
        /// Sends coordinates directly to one specific receiver without raising alarm.
        /// </summary>
        public static bool DispatchToSpecific(
            IEnemyIntelReceiver receiver,
            Vector3 worldPosition,
            object source = null)
        {
            if (receiver == null || IsDestroyedUnityObject(receiver) || !receiver.CanAcceptIntelOrder)
                return false;

            return receiver.TryReceiveIntelPosition(worldPosition, source);
        }

        private static bool TryValidateNavMeshReachable(
            IEnemyIntelReceiver receiver,
            Vector3 worldPosition,
            out Vector3 resolvedDestination)
        {
            resolvedDestination = worldPosition;
            NavMeshAgent agent = receiver.IntelNavMeshAgent;
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
                return false;

            var filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };

            if (!NavMesh.SamplePosition(worldPosition, out NavMeshHit hit, NavMeshSampleRadius, filter))
                return false;

            resolvedDestination = hit.position;
            _sharedPath ??= new NavMeshPath();
            Vector3 startPos = agent.nextPosition - Vector3.up * agent.baseOffset;
            return NavMesh.CalculatePath(startPos, resolvedDestination, filter, _sharedPath) &&
                   _sharedPath.status == NavMeshPathStatus.PathComplete;
        }

        private static bool IsDestroyedUnityObject(IEnemyIntelReceiver receiver)
        {
            if (receiver == null)
                return true;

            return receiver is UnityEngine.Object unityObj && unityObj == null;
        }
    }
}
