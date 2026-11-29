using Delivr.Application.Features.Auth;

namespace Delivr.Api.Cli;

public static class CreateUserCli
{
  public static bool IsRequested(string[] args) => args is ["create-user"];

  public static async Task<int> Run(IServiceProvider services, CancellationToken cancellationToken)
  {
    Console.Write("Full name: ");
    var fullName = Console.ReadLine();
    Console.Write("Email: ");
    var email = Console.ReadLine();
    Console.Write("Password: ");
    var password = Console.ReadLine();

    await using var scope = services.CreateAsyncScope();
    var handler = scope.ServiceProvider.GetRequiredService<CreateUserHandler>();
    var result = await handler.Handle(
        new CreateUserCommand(fullName, email, password),
        cancellationToken);

    return result.Match(
        user =>
        {
          Console.WriteLine($"Created user {user.Email.Value}.");
          return 0;
        },
        _ => Fail("A user with this email already exists."),
        error => Fail(error.Message),
        error => Fail(error.Message),
        error => Fail(error.Message));
  }

  private static int Fail(string message)
  {
    Console.Error.WriteLine(message);
    return 1;
  }
}
