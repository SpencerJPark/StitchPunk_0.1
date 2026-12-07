// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace DotsAnimationToolkit.Editor
{
    public static class RagdollDeathClipRecorder
    {
        private const float ContactProbeRadius = 0.02f;
        private const float SleepLinearSpeed = 0.05f;
        private const float SleepAngularSpeed = 0.05f;
        private const float FlatGroundHeight = 0f;

        private static readonly float3 WorldGravity = new float3(0f, -9.81f, 0f);
        private static readonly float3 GroundNormal = new float3(0f, 1f, 0f);

        private struct ResolvedBody
        {
            public Transform node;
            public RagdollBodyDefinition definition;
            public string pathKey;
            public int depth;
            public int parentBodyIndex;
            public quaternion restRelativeRotation;
            public float3 parentAnchorOffset;
        }

        // The preview simulation reports this on its toolbar; here it is a flag the caller reads after Record.
        public static bool LastRecordingEndedMoving { get; private set; }

        // Steps the rig's ragdoll from its rest pose on flat ground after one launch impulse on the root body, and
        // returns one track per body: the node pose relative to the prefab root per frame (frame 0 = rest).
        public static List<RecordedBodyTrack> Record(
            RigAsset rig, Vector3 launchImpulse, uint seed, float seconds, float framesPerSecond)
        {
            LastRecordingEndedMoving = false;
            List<RecordedBodyTrack> tracks = new List<RecordedBodyTrack>();
            if (rig == null || rig.sourcePrefab == null || rig.ragdollBodies == null || rig.ragdollBodies.Count == 0)
            {
                Debug.LogWarning("RagdollDeathClipRecorder: the rig has no ragdoll bodies or no source prefab; nothing recorded.");
                return tracks;
            }

            GameObject instance = UnityEngine.Object.Instantiate(rig.sourcePrefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                RecordFromInstance(rig, instance.transform, launchImpulse, seed, seconds, framesPerSecond, tracks);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
            return tracks;
        }

        private static void RecordFromInstance(
            RigAsset rig, Transform root, Vector3 launchImpulse, uint seed, float seconds, float framesPerSecond,
            List<RecordedBodyTrack> tracks)
        {
            List<ResolvedBody> bodies = ResolveBodies(rig, root);
            if (bodies.Count == 0)
            {
                Debug.LogWarning("RagdollDeathClipRecorder: none of the rig's ragdoll bodies resolve in the source prefab; nothing recorded.");
                return;
            }

            int bodyCount = bodies.Count;
            RagdollRigSettings rigSettings = rig.ragdollSettings;
            NativeArray<RagdollBodyParams> bodyParams = new NativeArray<RagdollBodyParams>(bodyCount, Allocator.Persistent);
            NativeArray<RagdollBodyState> bodyStates = new NativeArray<RagdollBodyState>(bodyCount, Allocator.Persistent);
            NativeList<RagdollContact> contacts = new NativeList<RagdollContact>(bodyCount, Allocator.Persistent);
            try
            {
                for (int index = 0; index < bodyCount; index++)
                {
                    RagdollBodyParams parameters = BuildBodyParams(bodies[index], rigSettings);
                    bodyParams[index] = parameters;
                    quaternion nodeRotation = bodies[index].node.rotation;
                    float3 nodePosition = bodies[index].node.position;
                    bodyStates[index] = new RagdollBodyState
                    {
                        position = nodePosition + math.mul(nodeRotation, parameters.boxCenter),
                        orientation = nodeRotation,
                        linearVelocity = float3.zero,
                        angularVelocity = float3.zero
                    };
                }

                float3 planeOrigin = bodyStates[0].position - math.mul(bodyStates[0].orientation, bodyParams[0].boxCenter);
                float3 rootPosition = root.position;
                quaternion inverseRootRotation = math.inverse((quaternion)root.rotation);

                // Seed 0 is invalid for Unity.Mathematics.Random.
                Random random = new Random(seed == 0u ? 1u : seed);
                float3 impulse = launchImpulse;
                RagdollBodyParams rootParams = bodyParams[0];
                RagdollBodyState rootState = bodyStates[0];
                float3 impulsePoint = rootState.position + random.NextFloat3(-0.5f, 0.5f) * rootParams.boxHalfExtents;
                float3 impulseTorque = random.NextFloat3(-1f, 1f) * math.length(impulse) * 0.2f;
                RagdollSolver.ApplyLaunchImpulse(in rootParams, ref rootState, in impulse, in impulsePoint, in impulseTorque);
                bodyStates[0] = rootState;

                for (int index = 0; index < bodyCount; index++)
                {
                    RecordedBodyTrack track = new RecordedBodyTrack();
                    track.targetId = bodies[index].definition.address.targetId;
                    tracks.Add(track);
                }

                float substepDeltaTime = rigSettings.substepHz > 0f ? 1f / rigSettings.substepHz : 1f / 120f;
                RagdollSolverSettings settings = new RagdollSolverSettings
                {
                    space = rigSettings.space,
                    worldGravity = WorldGravity,
                    planeOrigin = planeOrigin,
                    gravityScale = rigSettings.gravityScale,
                    frameRotation = quaternion.identity,
                    solverIterations = rigSettings.solverIterations > 0 ? rigSettings.solverIterations : (byte)6,
                    substepDeltaTime = substepDeltaTime,
                    jointStiffness = rigSettings.jointStiffness,
                    jointDamping = rigSettings.jointDamping,
                    sleepLinearSpeed = SleepLinearSpeed,
                    sleepAngularSpeed = SleepAngularSpeed
                };

                float frameDeltaTime = 1f / math.max(framesPerSecond, 1f);
                int frameCount = (int)math.round(seconds * framesPerSecond) + 1;
                float substepAccumulator = 0f;
                bool belowSleepThreshold = false;
                for (int frame = 0; frame < frameCount; frame++)
                {
                    if (frame > 0)
                    {
                        BuildGroundContacts(in bodyParams, in bodyStates, ref contacts);
                        NativeArray<RagdollContact> contactsView = contacts.AsArray();
                        substepAccumulator += frameDeltaTime;
                        int stepsToRun = (int)math.floor(substepAccumulator / substepDeltaTime);
                        for (int step = 0; step < stepsToRun; step++)
                        {
                            RagdollSolver.Step(in settings, in bodyParams, ref bodyStates, in contactsView, out belowSleepThreshold);
                            substepAccumulator -= substepDeltaTime;
                        }
                    }

                    for (int index = 0; index < bodyCount; index++)
                    {
                        RagdollBodyState state = bodyStates[index];
                        float3 nodePosition = state.position - math.mul(state.orientation, bodyParams[index].boxCenter);
                        tracks[index].positions.Add(math.mul(inverseRootRotation, nodePosition - rootPosition));
                        tracks[index].rotations.Add(math.mul(inverseRootRotation, state.orientation));
                    }
                }

                LastRecordingEndedMoving = !belowSleepThreshold;
            }
            finally
            {
                bodyParams.Dispose();
                bodyStates.Dispose();
                contacts.Dispose();
            }
        }

        private static void BuildGroundContacts(
            in NativeArray<RagdollBodyParams> bodyParams, in NativeArray<RagdollBodyState> bodyStates,
            ref NativeList<RagdollContact> contacts)
        {
            contacts.Clear();
            for (int bodyIndex = 0; bodyIndex < bodyStates.Length; bodyIndex++)
            {
                RagdollBodyParams parameters = bodyParams[bodyIndex];
                if (!parameters.CollidesWithWorld)
                {
                    continue;
                }
                RagdollBodyState state = bodyStates[bodyIndex];
                quaternion boxWorldOrientation = math.mul(state.orientation, parameters.boxRotation);
                RagdollSolver.ComputeBoxProjectedRadius(
                    in parameters.boxHalfExtents, in boxWorldOrientation, in GroundNormal, out float projectedRadius);

                contacts.Add(new RagdollContact
                {
                    bodyIndex = bodyIndex,
                    point = new float3(state.position.x, FlatGroundHeight, state.position.z),
                    normal = GroundNormal,
                    distance = state.position.y - FlatGroundHeight - projectedRadius - ContactProbeRadius,
                    referencePosition = state.position,
                    restitution = parameters.restitution,
                    friction = parameters.friction
                });
            }
        }

        private static List<ResolvedBody> ResolveBodies(RigAsset rig, Transform root)
        {
            List<ResolvedBody> bodies = new List<ResolvedBody>();
            for (int index = 0; index < rig.ragdollBodies.Count; index++)
            {
                RagdollBodyDefinition definition = rig.ragdollBodies[index];
                if (definition == null)
                {
                    continue;
                }
                Transform node = ResolveNode(rig, root, definition.address);
                if (node == null)
                {
                    continue;
                }
                string pathKey = BuildPathFromRoot(node, root);
                bodies.Add(new ResolvedBody
                {
                    node = node,
                    definition = definition,
                    pathKey = pathKey,
                    depth = string.IsNullOrEmpty(pathKey) ? 0 : pathKey.Split('/').Length,
                    parentBodyIndex = -1,
                    restRelativeRotation = quaternion.identity,
                    parentAnchorOffset = float3.zero
                });
            }

            // Stable insertion sort by depth so a parent always precedes its children.
            for (int index = 1; index < bodies.Count; index++)
            {
                ResolvedBody current = bodies[index];
                int scan = index - 1;
                while (scan >= 0 && bodies[scan].depth > current.depth)
                {
                    bodies[scan + 1] = bodies[scan];
                    scan--;
                }
                bodies[scan + 1] = current;
            }

            for (int index = 0; index < bodies.Count; index++)
            {
                ResolvedBody body = bodies[index];
                body.parentBodyIndex = FindNearestAncestorIndex(bodies, body.pathKey, index);
                if (body.parentBodyIndex >= 0)
                {
                    ResolvedBody parentBody = bodies[body.parentBodyIndex];
                    quaternion parentRotation = parentBody.node.rotation;
                    quaternion inverseParentRotation = math.inverse(parentRotation);
                    body.restRelativeRotation = math.mul(inverseParentRotation, (quaternion)body.node.rotation);
                    float3 parentCenterOfMass = (float3)parentBody.node.position
                        + math.mul(parentRotation, parentBody.definition.boxCenter);
                    body.parentAnchorOffset = math.mul(inverseParentRotation, (float3)body.node.position - parentCenterOfMass);
                }
                bodies[index] = body;
            }
            return bodies;
        }

        private static Transform ResolveNode(RigAsset rig, Transform root, in RigNodeAddress address)
        {
            switch (address.kind)
            {
                case RigNodeAddressKind.RigTarget:
                {
                    if (rig.targets == null)
                    {
                        return null;
                    }
                    for (int index = 0; index < rig.targets.Count; index++)
                    {
                        RigTargetDefinition target = rig.targets[index];
                        if (target != null && target.Id.Value == address.targetId)
                        {
                            return string.IsNullOrEmpty(target.sourceNodePath) ? root : root.Find(target.sourceNodePath);
                        }
                    }
                    return null;
                }

                case RigNodeAddressKind.Bone:
                    return FindByName(root, address.boneName);

                default:
                    return string.IsNullOrEmpty(address.hierarchyPath) ? root : root.Find(address.hierarchyPath);
            }
        }

        private static Transform FindByName(Transform root, string boneName)
        {
            if (root.name == boneName)
            {
                return root;
            }
            for (int index = 0; index < root.childCount; index++)
            {
                Transform found = FindByName(root.GetChild(index), boneName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        private static string BuildPathFromRoot(Transform node, Transform root)
        {
            List<string> segments = new List<string>();
            Transform walker = node;
            while (walker != null && walker != root)
            {
                segments.Add(walker.name);
                walker = walker.parent;
            }
            segments.Reverse();
            return string.Join("/", segments);
        }

        private static int FindNearestAncestorIndex(List<ResolvedBody> bodies, string pathKey, int selfIndex)
        {
            int bestIndex = -1;
            int bestDepth = -1;
            for (int candidateIndex = 0; candidateIndex < bodies.Count; candidateIndex++)
            {
                if (candidateIndex == selfIndex)
                {
                    continue;
                }
                string candidatePath = bodies[candidateIndex].pathKey;
                bool isAncestor = candidatePath.Length == 0
                    ? pathKey.Length > 0
                    : pathKey.Length > candidatePath.Length
                        && pathKey.StartsWith(candidatePath, StringComparison.Ordinal)
                        && pathKey[candidatePath.Length] == '/';
                if (isAncestor && bodies[candidateIndex].depth > bestDepth)
                {
                    bestDepth = bodies[candidateIndex].depth;
                    bestIndex = candidateIndex;
                }
            }
            return bestIndex;
        }

        // ActorBaker.BuildBodyParams' conversion, same as RagdollPreviewSimulation's copy.
        private static RagdollBodyParams BuildBodyParams(ResolvedBody body, RagdollRigSettings rigSettings)
        {
            RagdollBodyDefinition definition = body.definition;
            float3 boxHalfExtents = math.max(definition.boxSize, float3.zero) * 0.5f;

            RagdollSolver.ComputeBoxInverseInertia(
                definition.mass, in boxHalfExtents, out float invMass, out float3 invInertiaDiagonal);
            RagdollSolver.ResolveDampingSentinel(
                definition.linearDamping, rigSettings.defaultLinearDamping, out float resolvedLinearDamping);
            RagdollSolver.ResolveDampingSentinel(
                definition.angularDamping, rigSettings.defaultAngularDamping, out float resolvedAngularDamping);

            RagdollBodyFlags flags = RagdollBodyFlags.None;
            if (definition.collidesWithWorld)
            {
                flags |= RagdollBodyFlags.CollidesWithWorld;
            }
            if (body.parentBodyIndex < 0)
            {
                flags |= RagdollBodyFlags.IsRoot;
            }

            return new RagdollBodyParams
            {
                boxCenter = definition.boxCenter,
                boxHalfExtents = boxHalfExtents,
                boxRotation = quaternion.Euler(math.radians(definition.boxEulerAngles)),
                invMass = invMass,
                invInertiaDiagonal = invInertiaDiagonal,
                linearDamping = resolvedLinearDamping,
                angularDamping = resolvedAngularDamping,
                restitution = definition.restitution,
                friction = definition.friction,
                limitMin = math.radians(definition.limitMinDegrees),
                limitMax = math.radians(definition.limitMaxDegrees),
                swingLimit = math.radians(definition.swingLimitDegrees),
                twistLimit = math.radians(definition.twistLimitDegrees),
                restRelativeRotation = body.restRelativeRotation,
                parentAnchorOffset = body.parentAnchorOffset,
                parentBodyIndex = body.parentBodyIndex,
                selfGroup = definition.selfGroup,
                selfCollidesWith = definition.selfCollidesWith,
                flags = flags
            };
        }
    }
}
