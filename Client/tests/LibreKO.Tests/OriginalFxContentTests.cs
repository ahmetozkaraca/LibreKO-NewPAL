using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;

namespace LibreKO.Tests;

public class OriginalFxContentTests
{
    private static readonly string[] CodeNamedEffects =
    {
        "damage0_1", "target_pointer", "zone_pointer", "region_target_ka_wizard", "region_target_el_wizard",
        "karu_levelup", "elmo_levelup", "warp_ka", "warp_el", "stealth_cast", "clan_rank_1", "item_success",
        "item_fail", "fire_sword_target0_1", "ice_sword_target0_1", "lighting_sword_target0_1",
        "poison_sword_target0_1", "fire_sword0_1", "ice_sword0_1", "lighting_sword0_1", "poison_sword0_1",
        "fire_sword_tail0_1", "ice_sword_tail0_1", "lighting_sword_tail0_1", "poison_sword_tail0_1",
    };

    private static readonly int[] CodeFxIds = { 13042, 13080, 30732, 32160 };

    private static readonly string[] AmbientEffects =
    {
        "o_amb_campfire", "o_amb_warpstone", "o_amb_portal", "o_amb_waterfall", "o_amb_lava", "o_amb_torch",
    };

    private const string OriginalZonePattern = "zone_*";
    private const string FxPlacementFile = "fx_placements.json";

    private static string RepoRoot([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", ".."));

    private static string FxDir => Path.Combine(RepoRoot(), "Client", "assets", "original", "fx");

    private static IEnumerable<string> DefinitionFiles() =>
        Directory.GetFiles(FxDir, "*" + FxSources.JsonExtension)
            .Where(f => Path.GetFileName(f) is not (FxSources.IdTable or FxSources.SkillTable));

    private static bool EffectExists(string name) =>
        File.Exists(Path.Combine(FxDir, name.ToLowerInvariant() + FxSources.JsonExtension));

    [Fact]
    public void EveryDefinitionParsesWithKnownParts()
    {
        var files = DefinitionFiles().ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var def = FxDefinitionParser.Parse(File.ReadAllText(file));
            Assert.True(def != null, file);
            Assert.Equal(Path.GetFileNameWithoutExtension(file), def!.Name);
            Assert.NotEmpty(def.Parts);
            Assert.DoesNotContain(def.Parts, p => p.Kind == FxPartKind.Unknown);
        }
    }

    [Fact]
    public void EveryTextureAndMeshReferenceExists()
    {
        var texDir = Path.Combine(FxDir, FxSources.TextureFolder);
        var meshDir = Path.Combine(FxDir, FxSources.MeshFolder);
        foreach (var file in DefinitionFiles())
        {
            var def = FxDefinitionParser.Parse(File.ReadAllText(file))!;
            foreach (var part in def.Parts)
            {
                foreach (var stem in part.Textures)
                    Assert.True(File.Exists(Path.Combine(texDir, stem + FxSources.TextureExtension)), $"{file}: {stem}");
                if (part.Kind != FxPartKind.Mesh) continue;
                var meshPath = Path.Combine(meshDir, part.MeshRef + FxSources.JsonExtension);
                Assert.True(File.Exists(meshPath), $"{file}: {part.MeshRef}");
                var shape = FxDefinitionParser.ParseShape(File.ReadAllText(meshPath));
                Assert.NotNull(shape);
                Assert.NotEmpty(shape!.Surfaces);
                foreach (var surface in shape.Surfaces)
                foreach (var stem in surface.Textures)
                    Assert.True(File.Exists(Path.Combine(texDir, stem + FxSources.TextureExtension)), $"{part.MeshRef}: {stem}");
            }
        }
    }

    [Fact]
    public void TargetEffectsEndAndPngsShipWithKeepImports()
    {
        foreach (var png in Directory.GetFiles(Path.Combine(FxDir, FxSources.TextureFolder), "*" + FxSources.TextureExtension))
            Assert.Equal("[remap]\n\nimporter=\"keep\"\n", File.ReadAllText(png + ".import").ReplaceLineEndings("\n"));
        var entries = SkillFxOverrides.Parse(File.ReadAllText(Path.Combine(FxDir, FxSources.SkillTable)));
        foreach (var name in entries.Values.Select(e => e.TargetFx).OfType<string>().Distinct())
        {
            var def = FxDefinitionParser.Parse(File.ReadAllText(Path.Combine(FxDir, name + FxSources.JsonExtension)))!;
            Assert.All(def.Parts, p => Assert.True(p.Life > FxPartDef.Epsilon, $"{name} part {p.Index} never ends"));
        }
    }

    [Fact]
    public void EveryCatalogSkillMapsToExistingEffects()
    {
        var catalog = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(RepoRoot(), "Server", "LibreKO.Game", "Seed", "Catalog", "Skills.json")));
        var entries = SkillFxOverrides.Parse(File.ReadAllText(Path.Combine(FxDir, FxSources.SkillTable)));
        foreach (var skill in catalog.RootElement.EnumerateArray())
        {
            int id = skill.GetProperty("Id").GetInt32();
            Assert.True(entries.TryGetValue(id, out var entry), $"skill {id} has no effects");
            var names = new[] { entry!.SelfFx1, entry.SelfFx2, entry.FlyingFx, entry.TargetFx };
            Assert.Contains(names, n => n != null);
            foreach (var name in names)
                if (name != null)
                    Assert.True(EffectExists(name), $"skill {id}: {name}");
        }
    }

    [Fact]
    public void EveryClientSkillMapsToExistingEffects()
    {
        var skills = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(RepoRoot(), "Client", "assets", "original", "data", "skills.json")));
        var entries = SkillFxOverrides.Parse(File.ReadAllText(Path.Combine(FxDir, FxSources.SkillTable)));
        int count = 0;
        foreach (var skill in skills.RootElement.EnumerateObject())
        {
            count++;
            int id = int.Parse(skill.Name);
            Assert.True(entries.TryGetValue(id, out var entry), $"skill {id} has no effects");
            var names = new[] { entry!.SelfFx1, entry.SelfFx2, entry.FlyingFx, entry.TargetFx };
            Assert.True(entry.TargetFx != null || entry.SelfFx2 != null, $"skill {id} shows nothing when it lands");
            foreach (var name in names)
                if (name != null)
                    Assert.True(EffectExists(name), $"skill {id}: {name}");
        }
        Assert.True(count > 0);
    }

    [Fact]
    public void CodeNamedEffectsAndIdsResolveToOriginals()
    {
        foreach (var name in CodeNamedEffects) Assert.True(EffectExists(name), name);
        var ids = FxDefinitionParser.ParseIdTable(File.ReadAllText(Path.Combine(FxDir, FxSources.IdTable)));
        foreach (int id in CodeFxIds)
        {
            Assert.True(ids.TryGetValue(id, out var name), $"fx id {id}");
            Assert.True(EffectExists(name!), name);
        }
    }

    [Fact]
    public void AmbientEffectsParseAndKeepRunning()
    {
        foreach (var name in AmbientEffects)
        {
            Assert.True(EffectExists(name), name);
            var def = FxDefinitionParser.Parse(File.ReadAllText(Path.Combine(FxDir, name + FxSources.JsonExtension)))!;
            Assert.Contains(def.Parts, p => p.Life <= FxPartDef.Epsilon);
        }
    }

    [Fact]
    public void EveryMapPlacementNamesAnExistingEffect()
    {
        var zones = Directory.GetDirectories(Path.Combine(RepoRoot(), "Client", "assets", "terrain"), OriginalZonePattern);
        Assert.NotEmpty(zones);
        int placed = 0;
        foreach (var zone in zones)
        {
            var path = Path.Combine(zone, FxPlacementFile);
            Assert.True(File.Exists(path), path);
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var entry in doc.RootElement.EnumerateArray())
            {
                string name = entry.GetProperty("fx").GetString()!;
                Assert.True(EffectExists(name), $"{path}: {name}");
                Assert.Equal(3, entry.GetProperty("p").GetArrayLength());
                Assert.Equal(4, entry.GetProperty("q").GetArrayLength());
                placed++;
            }
        }
        Assert.True(placed > 0);
    }

    [Fact]
    public void OriginalMoonShipsForTheSky()
    {
        var moon = Path.Combine(RepoRoot(), "Client", "assets", "original", "sky", "moon.png");
        Assert.True(File.Exists(moon));
        Assert.True(File.Exists(moon + ".import"));
    }
}
