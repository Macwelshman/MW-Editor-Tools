using System;
using System.Reflection;

namespace MW.EditorTools.Modules.Targeting
{
    internal static class TargetingCompatibility
    {
        internal static MethodInfo FindInspectorRefresh(Type inspector) =>
            FindMethod(inspector, "UpdateParent", BindingFlags.NonPublic, typeof(void), typeof(bool));

        internal static string GetFailure(Type inspector, Type raycast, Type result, Guid game, Guid entities)
        {
            var read = FindMethod(raycast, "GetRaycastResult", BindingFlags.Public, typeof(bool), result.MakeByRefType());
            if (read == null || !read.GetParameters()[0].IsOut)
                return "Required public bool ToolRaycastSystem.GetRaycastResult(out RaycastResult) is unavailable.";
            if (FindInspectorRefresh(inspector) == null)
                return "Required nonpublic void InspectorPanelSystem.UpdateParent(bool) is unavailable.";
            // Signatures alone cannot establish native raycast ownership or inspector
            // refresh ordering. Keep the reviewed Game/ECS pair as a behavioral gate.
            if (!VerifiedGameBuild.Recovery(game, entities))
                return $"Raycast and inspector refresh behavior has not been verified for Game MVID {game:D} and Unity.Entities MVID {entities:D}.";
            return null;
        }

        private static MethodInfo FindMethod(Type type, string name, BindingFlags visibility, Type returns, Type parameter)
        {
            var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.DeclaredOnly | BindingFlags.ExactBinding | visibility,
                null, new[] { parameter }, null);
            return method != null && !method.IsGenericMethod && !method.IsAbstract && method.ReturnType == returns ? method : null;
        }
    }
}
