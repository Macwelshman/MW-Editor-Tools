using System;
using MW.EditorTools;

class Program
{
    static int checks;
    static void Check(bool result, string message) { if (!result) throw new Exception(message); checks++; }
    static Guid Id(string value) => new Guid(value);
    static void Main()
    {
        var games = new[] { Id("e15551e9-3dea-4855-8dde-1da3cea7d7ef"), Id("e8325128-556a-460d-a950-497d90b3627c"), Id("46198354-d4f9-4d23-bf32-7e3c085d8b92"), Id("ecf87db7-8e0a-4360-885b-e78dd9a1e871"), Id("a60b6406-9c42-47a2-b6fe-fc4cb2d36e3d"), Guid.Empty };
        var entities = new[] { Id("3d6b23ae-b281-44a6-a5f4-cbd5fd3d75e6"), Id("17879230-8daa-4d82-a555-54adcb15b372"), Id("bfb47e8c-9b6e-4acf-8c6d-c80a7bff1c41"), Id("448ca7c5-2c89-4230-9733-5ec411e01f75"), Guid.Empty };
        var cores = new[] { Id("b5ff7e4e-51b0-4c1f-a177-2afdfc22906b"), Id("f90c5161-26b4-48fb-85ee-6833d6a86540"), Id("4e1271d0-ee7e-4fff-afd8-c460d5ad5c2d"), Id("1219256e-74b8-46e2-a180-57dfc62132b3"), Guid.Empty };
        var collections = new[] { Id("0e5688e6-8747-4130-b712-7b3c25780e8b"), Id("f4863c05-b364-48ed-a003-9c869d32c740"), Id("1817618d-5b2d-40eb-9904-1021cd3b6e28"), Id("12137c26-81c5-46c7-b64b-ba0413e55577"), Guid.Empty };
        var unity = new[] { Id("f4ddbc30-cb47-4061-9107-4a184ca0481e"), Id("249ce684-a5c2-4e09-bd3b-cb6d8d7a862e"), Id("4951ab81-44ac-480a-9dbc-bef7fda2a8c4"), Id("3d53097a-6322-4d8f-acf3-df3270f29e6e"), Guid.Empty };
        for (int g = 0; g < games.Length; g++)
        {
            Check(VerifiedGameBuild.Game(games[g]) == (g < games.Length - 1), "known Game builds only");
            Check(VerifiedGameBuild.NativeSurfaceBatch(games[g]) == (g == 3 || g == 4), "surface batch requires a verified native Replace tool");
            int profile = g == 4 ? 3 : g;
            for (int d = 0; d < entities.Length; d++)
            {
                Check(VerifiedGameBuild.Recovery(games[g], entities[d]) == (g < games.Length - 1 && profile == d), "Undo rejects mismatched or unknown ECS");
                Check(VerifiedGameBuild.Environment(games[g], entities[d]) == (g < games.Length - 1 && profile == d), "Environment rejects mismatched or unknown ECS");
                Check(VerifiedGameBuild.Outlines(games[g], cores[d]) == (g < games.Length - 1 && profile == d), "outlines reject mismatched or unknown rendering core");
                for (int u = 0; u < unity.Length; u++)
                    Check(VerifiedGameBuild.AreaCollections(games[g], collections[d], unity[u]) == (g < games.Length - 1 && profile == d && profile == u), "allocator rejects mixed collection builds");
            }
        }
        Console.WriteLine("PASS: " + checks + " stable/beta/current/unknown and mixed-build profile checks.");
    }
}
