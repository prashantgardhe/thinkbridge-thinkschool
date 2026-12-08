namespace Tests.Domain;
public class CollectionTests
{
    [Fact]
    public void Create_WithEmptyName_Throws()
    {
        var act = () => new Collection("", ownerId: 1);

        act.Should().Throw<ArgumentException>()
            .WithMessage("Collection name is required.");
    }

    [Fact]
    public void Create_WithNameLongerThan80Characters_Throws()
    {
        var name = new string('a', 81);

        var act = () => new Collection(name, ownerId: 1);

        act.Should().Throw<ArgumentException>()
            .WithMessage("Collection name must be between 3 and 80 characters.");
    }

    [Fact]
    public void AddItem_51stItem_Throws()
    {
        var collection = new Collection("Favourites", ownerId: 1);
        for (var quoteId = 1; quoteId <= 50; quoteId++) collection.AddItem(quoteId);

        var act = () => collection.AddItem(51);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("A collection cannot contain more than 50 quotes.");
        collection.Items.Should().HaveCount(50);
    }

    [Fact]
    public void AddItem_DuplicateQuoteId_Throws()
    {
        var collection = new Collection("Favourites", ownerId: 1);
        collection.AddItem(7);

        var act = () => collection.AddItem(7);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("This quote already exists in the collection.");
        collection.Items.Should().ContainSingle();
    }

    [Fact]
    public void RemoveItem_NonExistentQuoteId_Throws()
    {
        var collection = new Collection("Favourites", ownerId: 1);

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Quote does not exist in this collection.");
    }

    [Fact]
    public void AddThenRemove_SameQuote_LeavesZeroItems()
    {
        var collection = new Collection("Favourites", ownerId: 1);

        collection.AddItem(7);
        collection.RemoveItem(7);

        collection.Items.Should().BeEmpty();
    }
}
