using BooksCatalog.Application.UseCase.Books.Commands.CreateBook;
using BooksCatalog.Application.UseCase.Books.Commands.DeleteBook;
using BooksCatalog.Application.UseCase.Books.Commands.UpdateBook;
using BooksCatalog.Application.UseCase.Books.Queries.GetBook;
using BooksCatalog.Application.UseCase.Books.Queries.GetBooksByFilter;
using BooksCatalog.Domain;
using Microsoft.Extensions.DependencyInjection;
using MitMediator;
using MitMediator.AutoApi.HttpMediator;

var baseApiUrl = "api";
var httpClientName = "baseHttpClient";
var serviceCollection = new ServiceCollection();
serviceCollection.AddHttpClient(httpClientName, client => { client.BaseAddress = new Uri(args.FirstOrDefault() ?? "https://localhost:7127/"); });
serviceCollection.AddScoped(typeof(IHttpHeaderInjector<,>), typeof(AuthorizationHeaderInjection<,>));
serviceCollection.AddScoped<IClientMediator, HttpMediator>(c => new HttpMediator(c, baseApiUrl, httpClientName));

await using var provider = serviceCollection.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var httpMediator = scope.ServiceProvider.GetRequiredService<IClientMediator>();

while (true)
{
    Console.WriteLine("Commands:");
    Console.WriteLine("1. Show all books");
    Console.WriteLine("2. Show book by id");
    Console.WriteLine("3. Delete book by id");
    Console.WriteLine("4. Change book title by id");
    Console.WriteLine("5. Add new book");
    Console.WriteLine("0. Exit");
    Console.Write("> ");
    var input = Console.ReadLine();
    if (input is null or "0") break;

    try
    {
        switch (input)
        {
            case "1":
                await ShowAllBooks();
                break;
            case "2":
                await ShowBookById();
                break;
            case "3":
                await DeleteBookById();
                break;
            case "4":
                await ChangeBookTitleById();
                break;
            case "5":
                await CreateNewBook();
                break;
            default:
                Console.WriteLine("Enter a number from 0 to 5.");
                break;
        }
    }
    catch (HttpRequestException ex)
    {
        Console.Error.WriteLine($"Request failed ({ex.StatusCode}): {ex.Message}");
    }
}

async ValueTask ShowAllBooks()
{
    var booksResponse = await httpMediator.SendAsync<GetBooksQuery, GetBooksResponse>(new GetBooksQuery(), CancellationToken.None);
    Console.WriteLine($"Books total count: {booksResponse.TotalCount}");
    Console.WriteLine("Books:");
    foreach (var book in booksResponse.Items)
    {
        Console.WriteLine($"{book.BookId}: {book.Title}");
    }
    Console.WriteLine();
}

async ValueTask ShowBookById()
{
    Console.Write("Book id:>");
    var idStr = Console.ReadLine();
    if (int.TryParse(idStr, out var bookId))
    {
        var command = new GetBookQuery { Key = bookId };
        var book = await httpMediator.SendAsync<GetBookQuery, Book>(command, CancellationToken.None);
        Console.WriteLine($"id:{book.BookId}, title: {book.Title}");
        Console.WriteLine();
    }
}

async ValueTask DeleteBookById()
{
    Console.Write("Book id:>");
    var idStr = Console.ReadLine();
    if (int.TryParse(idStr, out var bookId))
    {
        var command = new DeleteBookCommand { Key = bookId };
        await httpMediator.SendAsync(command, CancellationToken.None);
        Console.WriteLine("Deleted");
        Console.WriteLine();
    }
}

async ValueTask ChangeBookTitleById()
{
    Console.Write("Book id:>");
    var idStr = Console.ReadLine();
    if (int.TryParse(idStr, out var bookId))
    {
        var getBookCommand = new GetBookQuery { Key = bookId };
        var book = await httpMediator.SendAsync<GetBookQuery, Book>(getBookCommand, CancellationToken.None);
        Console.Write("New title:>");
        var newTitle = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(newTitle))
        {
            Console.WriteLine("Invalid title.");
            return;
        }
        var updatedBookCommand = new UpdateBookCommand()
        {
            Key = bookId,
            Title = newTitle,
            AuthorId = book.Author.AuthorId,
            GenreName = book.Genre.GenreName,
        };
        book = await httpMediator.SendAsync<UpdateBookCommand, Book>(updatedBookCommand, CancellationToken.None);
        Console.WriteLine("New book info:");
        Console.WriteLine($"id:{book.BookId}, title: {book.Title}");
        Console.WriteLine();
    }
}

async ValueTask CreateNewBook()
{
    Console.Write("New book title:>");
    var newTitle = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(newTitle))
    {
        Console.WriteLine("Invalid title.");
        return;
    }
    var createBookCommand = new CreateBookCommand()
    {
        Title = newTitle,
        AuthorId = 1,
        GenreName = "Mystery / Thriller"
    };
    var book = await httpMediator.SendAsync<CreateBookCommand, CreatedBookResponse>(createBookCommand, CancellationToken.None);
    Console.WriteLine("New book info:");
    Console.WriteLine($"id:{book.BookId}, title: {book.Title}");
    Console.WriteLine();
}

public class AuthorizationHeaderInjection<TRequest, TResponse> : IHttpHeaderInjector<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    public ValueTask<(string, string)?> GetHeadersAsync(CancellationToken cancellationToken)
    {
        var result = ("Authorization", "Bearer 123");
        return ValueTask.FromResult<(string, string)?>(result);
    }
}