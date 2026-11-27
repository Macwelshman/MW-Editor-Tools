using System;

namespace MW.EditorTools
{
    // Exact profiles, not independent allowlists: never accept a mixed installation.
    // Selected IL, private fields and dependency contracts are recorded in
    // docs/evidence/performance-test-20261028. Unknown builds remain disabled.
    internal static class VerifiedGameBuild
    {
        internal static readonly Guid StableGame = new Guid("e15551e9-3dea-4855-8dde-1da3cea7d7ef");
        internal static readonly Guid PerformanceGame = new Guid("e8325128-556a-460d-a950-497d90b3627c");
        private static readonly Guid StableEntities = new Guid("3d6b23ae-b281-44a6-a5f4-cbd5fd3d75e6");
        private static readonly Guid PerformanceEntities = new Guid("17879230-8daa-4d82-a555-54adcb15b372");
        private static readonly Guid StableCore = new Guid("b5ff7e4e-51b0-4c1f-a177-2afdfc22906b");
        private static readonly Guid PerformanceCore = new Guid("f90c5161-26b4-48fb-85ee-6833d6a86540");
        private static readonly Guid StableCollections = new Guid("0e5688e6-8747-4130-b712-7b3c25780e8b");
        private static readonly Guid PerformanceCollections = new Guid("f4863c05-b364-48ed-a003-9c869d32c740");
        private static readonly Guid StableUnityCollections = new Guid("f4ddbc30-cb47-4061-9107-4a184ca0481e");
        private static readonly Guid PerformanceUnityCollections = new Guid("249ce684-a5c2-4e09-bd3b-cb6d8d7a862e");

        // November installed profile. See docs/evidence/compatibility-20261110.md.
        private static readonly Guid CurrentGame = new Guid("46198354-d4f9-4d23-bf32-7e3c085d8b92");
        private static readonly Guid CurrentEntities = new Guid("bfb47e8c-9b6e-4acf-8c6d-c80a7bff1c41");
        private static readonly Guid CurrentCore = new Guid("4e1271d0-ee7e-4fff-afd8-c460d5ad5c2d");
        private static readonly Guid CurrentCollections = new Guid("1817618d-5b2d-40eb-9904-1021cd3b6e28");
        private static readonly Guid CurrentUnityCollections = new Guid("4951ab81-44ac-480a-9dbc-bef7fda2a8c4");

        // Cities: Skylines II 1.6.5f1. See docs/evidence/compatibility-20261120.md.
        internal static readonly Guid Beta165Game = new Guid("ecf87db7-8e0a-4360-885b-e78dd9a1e871");
        private static readonly Guid Beta165Entities = new Guid("448ca7c5-2c89-4230-9733-5ec411e01f75");
        private static readonly Guid Beta165Core = new Guid("1219256e-74b8-46e2-a180-57dfc62132b3");
        private static readonly Guid Beta165Collections = new Guid("12137c26-81c5-46c7-b64b-ba0413e55577");
        private static readonly Guid Beta165UnityCollections = new Guid("3d53097a-6322-4d8f-acf3-df3270f29e6e");

        // Cities: Skylines II 1.7.0f1 uses the same audited dependency assemblies as 1.6.5f1.
        internal static readonly Guid Beta170Game = new Guid("a60b6406-9c42-47a2-b6fe-fc4cb2d36e3d");

        private static bool NovemberBeta(Guid game) => game == Beta165Game || game == Beta170Game;

        internal static bool NativeSurfaceBatch(Guid game) => NovemberBeta(game);

        internal static bool Environment(Guid game, Guid entities) => Recovery(game, entities);

        internal static bool Game(Guid game) => game == StableGame || game == PerformanceGame || game == CurrentGame || NovemberBeta(game);
        internal static bool Recovery(Guid game, Guid entities) =>
            game == StableGame && entities == StableEntities ||
            game == PerformanceGame && entities == PerformanceEntities ||
            game == CurrentGame && entities == CurrentEntities ||
            NovemberBeta(game) && entities == Beta165Entities;
        internal static bool Outlines(Guid game, Guid core) =>
            game == StableGame && core == StableCore ||
            game == PerformanceGame && core == PerformanceCore ||
            game == CurrentGame && core == CurrentCore ||
            NovemberBeta(game) && core == Beta165Core;
        internal static bool AreaCollections(Guid game, Guid collections, Guid unityCollections) =>
            game == StableGame && collections == StableCollections && unityCollections == StableUnityCollections ||
            game == PerformanceGame && collections == PerformanceCollections && unityCollections == PerformanceUnityCollections ||
            game == CurrentGame && collections == CurrentCollections && unityCollections == CurrentUnityCollections ||
            NovemberBeta(game) && collections == Beta165Collections && unityCollections == Beta165UnityCollections;
    }
}
