using System.Text.Json;
using Notes.API.Utils;

namespace Notes.API.Tests;

/// <summary>
///     The sort keys, against the cases that the web app's <c>sync/keys.ts</c> is tested with too.
/// </summary>
public class SortKeysTests
{
    private static readonly JsonElement Cases = LoadCases();

    private static JsonElement LoadCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "keys.cases.json")));
        return document.RootElement.Clone();
    }

    private static string[] GetStrings(JsonElement test, string name)
        => test.GetProperty(name).EnumerateArray().Select(e => e.GetString()!).ToArray();

    [Fact]
    public void IsValid_MatchesTheWebApp()
        => Assert.All(Cases.GetProperty("valid").EnumerateArray(),
                      test => Assert.Equal(test.GetProperty("valid").GetBoolean(), SortKeys.IsValid(test.GetProperty("key").GetString()!)));

    [Fact]
    public void GetBetween_MatchesTheWebApp()
        => Assert.All(Cases.GetProperty("between").EnumerateArray(),
                      test => Assert.Equal(test.GetProperty("key").GetString(), SortKeys.GetBetween(test.GetProperty("previous").GetString(), GetStrings(test, "following"))));

    [Fact]
    public void GetBeside_MatchesTheWebApp()
        => Assert.All(Cases.GetProperty("beside").EnumerateArray(),
                      test => Assert.Equal(test.GetProperty("key").GetString(),
                                           SortKeys.GetBeside(GetStrings(test, "others"), test.GetProperty("neighbour").GetInt32(), test.GetProperty("after").GetBoolean())));

    [Fact]
    public void GetBetween_KeepsTheOrderOfAGrowingList()
    {
        var random = new Random(1);
        var keys   = new List<string>();
        for (var i = 0; i < 2000; i++)
        {
            // Often the same place, where the keys get long
            var index = i % 2 == 0
                            ? random.Next(keys.Count + 1)
                            : Math.Min(keys.Count, 10);

            keys.Insert(index,
                        SortKeys.GetBetween(index > 0
                                                ? keys[index - 1]
                                                : null,
                                            keys.Skip(index)));
        }

        Assert.All(keys, key => Assert.True(SortKeys.IsValid(key)));
        Assert.Equal(keys.Order(StringComparer.Ordinal), keys);
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }
}
