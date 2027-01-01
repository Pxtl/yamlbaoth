using Yamlbaoth.YbindModel;
using Yamlbaoth.YbRaw;

namespace Yamlbaoth.Tests.YbRaw;

public class YbRawPipelineTests {
    [Fact]
    public void ShoppingList_OrdersLayersTopologically() {
        var a = new YbindTable { Name = "A", Table = "dbo.A" };
        var b = new YbindTable { Name = "B", Table = "dbo.B" };
        var ybind = new Ybind {
            Layers = {
                // B is declared first but depends on A, so A's tables come first.
                new YbindLayer { Name = "lB", DependsOn = { "lA" }, Tables = { b } },
                new YbindLayer { Name = "lA", Tables = { a } },
            }
        };

        var names = YbRawPipeline.BuildTopologicallySortedDataRequestList(ybind).Select(t => t.Name!).ToList();

        names.Should().Equal("A", "B");
    }

    [Fact]
    public void ShoppingList_PutsReferencedTableBeforeReferencingChild() {
        var child = new YbindChild {
            Name = "C",
            Table = "dbo.C",
            Relation = new YbindChildRelation { From = { "P_Key" }, To = { "C_PKey" } },
        };
        var parent = new YbindTable { Name = "P", Table = "dbo.P" };
        parent.Children.Add(child);
        var ybind = new Ybind {
            Layers = { new YbindLayer { Name = "l", Tables = { parent } } }
        };

        var names = YbRawPipeline.BuildTopologicallySortedDataRequestList(ybind).Select(t => t.Name!).ToList();

        names.Should().Equal("P", "C");
    }

    [Fact]
    public void ShoppingList_IsStableForSiblingTables() {
        var first = new YbindTable { Name = "First", Table = "dbo.First" };
        var second = new YbindTable { Name = "Second", Table = "dbo.Second" };
        var ybind = new Ybind {
            Layers = { new YbindLayer { Name = "l", Tables = { first, second } } }
        };

        var names = YbRawPipeline.BuildTopologicallySortedDataRequestList(ybind).Select(t => t.Name!).ToList();

        names.Should().Equal("First", "Second");
    }
}
