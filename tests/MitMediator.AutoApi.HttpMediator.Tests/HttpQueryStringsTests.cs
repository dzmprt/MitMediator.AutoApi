using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi.HttpMediator.Tests;

public class HttpQueryStringsExtensionsTests
{
    private sealed class Node
    {
        public Node? Child { get; set; }
    }

    [Fact]
    public void Multipart_KeepsIndicesAndDefaultValues()
    {
        var request = new { Enabled = false, Ids = new int?[] { null, 0, 3 }, Tags = new[] { "a", "b" } };
        var fields = request.GetFormFields().ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Equal("false", fields["Enabled"]);
        Assert.Equal("", fields["Ids[0]"]);
        Assert.Equal("0", fields["Ids[1]"]);
        Assert.Equal("3", fields["Ids[2]"]);
        Assert.Equal("a", fields["Tags[0]"]);
        Assert.Equal("b", fields["Tags[1]"]);
    }

    [Fact]
    public void CyclicGraph_StopsBeforeStackOverflow()
    {
        var node = new Node();
        node.Child = node;
        Assert.Throws<InvalidOperationException>(() => node.ToQueryString());
    }

    [Fact]
    public void Collections_EncodeIndexedFieldsAndNullableItems()
    {
        var query = new
        {
            Rows = new[] { new { Name = "a&b" }, new { Name = "a+b" } },
            Values = new int?[] { 0, null, 2 }
        }.ToQueryString();

        Assert.Contains("Rows%5B0%5D.Name=a%26b", query);
        Assert.Contains("Rows%5B1%5D.Name=a%2Bb", query);
        Assert.Contains("Values=0&Values=&Values=2", query);
    }

    [Fact]
    public void Collection_IsEnumeratedOnce()
    {
        var collection = new OneShotEnumerable(["one", "two"]);

        var result = collection.ToQueryString();

        Assert.Equal(1, collection.EnumerationCount);
        Assert.Contains("one", result);
        Assert.Contains("two", result);
    }

    private class SimpleModel
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public bool IsActive { get; set; }
        public DateTime Created { get; set; }
        public Guid Token { get; set; }
    }

    private class NestedModel
    {
        public SimpleModel? Inner { get; set; }
        public string? Comment { get; set; }
    }

    private enum Status { None, Active, Disabled }

    private class EnumModel
    {
        public Status Status { get; set; }
    }

    private class ModelWithRouteKeys : IKeyRequest<int, int>
    {
        public int Key { get; init; }
        public int Key1 { get; init; }
        public int Key2 { get; init; }
        public string? KeyName { get; init; }
        public string? Value { get; init; }
    }

    [Fact]
    public void NullObject_ReturnsEmpty()
    {
        object? obj = null;
        var result = obj.ToQueryString();
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void EmptyObject_ReturnsEmpty()
    {
        var obj = new SimpleModel();
        var result = obj.ToQueryString();
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void PrimitiveValues_AreSerialized()
    {
        var obj = new SimpleModel
        {
            Id = 42,
            Name = "Test",
            IsActive = true,
            Created = new DateTime(2024, 12, 31, 0, 0, 0, DateTimeKind.Utc),
            Token = Guid.Parse("11111111-1111-1111-1111-111111111111")
        };

        var result = obj.ToQueryString();

        Assert.Contains("Id=42", result);
        Assert.Contains("Name=Test", result);
        Assert.Contains("IsActive=true", result);
        Assert.Contains("Created=2024-12-31T00%3A00%3A00.000Z", result);
        Assert.Contains("Token=11111111-1111-1111-1111-111111111111", result);
    }

    [Fact]
    public void NestedObject_IsFlattened()
    {
        var obj = new NestedModel
        {
            Comment = "Hello",
            Inner = new SimpleModel
            {
                Id = 1,
                Name = "Nested",
                IsActive = true
            }
        };

        var result = obj.ToQueryString();

        Assert.Contains("Comment=Hello", result);
        Assert.Contains("Inner.Id=1", result);
        Assert.Contains("Inner.Name=Nested", result);
        Assert.Contains("Inner.IsActive=true", result);
    }

    [Fact]
    public void Collection_IsSerialized()
    {
        var list = new[] { "one", "two" };
        var result = list.ToQueryString();

        Assert.Contains("one", result);
        Assert.Contains("two", result);
    }

    [Fact]
    public void EmptyCollection_IsIgnored()
    {
        var list = Array.Empty<string>();
        var result = list.ToQueryString();
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Enum_IsSerialized()
    {
        var obj = new EnumModel { Status = Status.Active };
        var result = obj.ToQueryString();
        Assert.Contains("Status=Active", result);
    }

    [Fact]
    public void DefaultValues_AreIgnored()
    {
        var obj = new SimpleModel
        {
            Id = 0,
            Name = "",
            IsActive = false,
            Created = DateTime.MinValue,
            Token = Guid.Empty
        };

        var result = obj.ToQueryString();
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void NullableTypes_AreHandled()
    {
        var obj = new { Value = (int?)null };
        var result = obj.ToQueryString();
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void DateTimeOffset_IsSerializedCorrectly()
    {
        var dto = new DateTimeOffset(2024, 12, 31, 0, 0, 0, TimeSpan.Zero);
        var obj = new { Timestamp = dto };
        var result = obj.ToQueryString();
        Assert.Contains("Timestamp=2024-12-31T00%3A00%3A00.000Z", result);
    }

    [Fact]
    public void RouteKeyProperties_AreExcludedButOtherKeyPrefixedPropertiesRemain()
    {
        var obj = new ModelWithRouteKeys
        {
            Key = 1,
            Key1 = 2,
            Key2 = 3,
            KeyName = "name",
            Value = "value"
        };

        var result = obj.ToQueryString();

        Assert.Contains("Key=1", result);
        Assert.DoesNotContain("Key1=", result);
        Assert.DoesNotContain("Key2=", result);
        Assert.Contains("KeyName=name", result);
        Assert.Contains("Value=value", result);
    }

    [Fact]
    public void OrdinaryKeyNames_AreSerialized()
    {
        var model = new { Key = "first", Key1 = 7 };

        Assert.Equal("?Key=first&Key1=7", model.ToQueryString());
    }

    [Fact]
    public void ExplicitNullableDefaults_AndCollectionDefaults_AreSerialized()
    {
        var model = new { Enabled = (bool?)false, Count = (int?)0, Missing = (int?)null, Numbers = new[] { 0, 1 } };

        Assert.Equal("?Enabled=false&Count=0&Numbers=0&Numbers=1", model.ToQueryString());
    }

    private sealed class OneShotEnumerable(string[] values) : System.Collections.IEnumerable
    {
        public int EnumerationCount { get; private set; }

        public System.Collections.IEnumerator GetEnumerator()
        {
            EnumerationCount++;
            if (EnumerationCount > 1)
            {
                throw new InvalidOperationException("The sequence was enumerated more than once.");
            }

            return values.GetEnumerator();
        }
    }
}