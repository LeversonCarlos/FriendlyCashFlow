using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Messaging;
using CashFlow.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace CashFlow.UnitTests.Application;

/// <summary>The gates every use case passes through before its handler runs.</summary>
public class PipelineTests
{
   private sealed record Read : IQuery<string>;

   [RequireRole(WorkspaceRole.Editor)]
   private sealed record Write(string Text) : IQuery<string>;

   [InteractiveOnly]
   private sealed record ManageAccount : IQuery<string>;

   [Anonymous]
   private sealed record SignIn : IQuery<string>;

   private sealed class Handlers :
      IRequestHandler<Read, string>, IRequestHandler<Write, string>, IRequestHandler<ManageAccount, string>, IRequestHandler<SignIn, string>
   {
      public Task<string> Handle(Read request, CancellationToken ct) => Task.FromResult("read");
      public Task<string> Handle(Write request, CancellationToken ct) => Task.FromResult("written");
      public Task<string> Handle(ManageAccount request, CancellationToken ct) => Task.FromResult("managed");
      public Task<string> Handle(SignIn request, CancellationToken ct) => Task.FromResult("signed in");
   }

   private sealed class WriteValidator : IValidator<Write>
   {
      public void Validate(Write request, ValidationErrors errors)
      {
         if (string.IsNullOrWhiteSpace(request.Text)) errors.Add("text", "Preencha este campo.");
      }
   }

   private static (IDispatcher Dispatcher, CurrentUser User) Build()
   {
      var services = new ServiceCollection();
      services.AddScoped<CurrentUser>();
      services.AddScoped<ICurrentUser>(x => x.GetRequiredService<CurrentUser>());
      services.AddScoped<IDispatcher, Dispatcher>();
      services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
      services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
      services.AddScoped<IRequestHandler<Read, string>, Handlers>();
      services.AddScoped<IRequestHandler<Write, string>, Handlers>();
      services.AddScoped<IRequestHandler<ManageAccount, string>, Handlers>();
      services.AddScoped<IRequestHandler<SignIn, string>, Handlers>();
      services.AddScoped<IValidator<Write>, WriteValidator>();

      var provider = services.BuildServiceProvider().CreateScope().ServiceProvider;
      return (provider.GetRequiredService<IDispatcher>(), provider.GetRequiredService<CurrentUser>());
   }

   [Fact]
   public async Task Nobody_reads_without_signing_in()
   {
      var (dispatcher, _) = Build();
      var failure = await Assert.ThrowsAsync<AppException>(() => dispatcher.Send(new Read()));
      Assert.Equal(401, failure.Status);
   }

   [Fact]
   public async Task Anonymous_requests_need_no_session()
   {
      var (dispatcher, _) = Build();
      Assert.Equal("signed in", await dispatcher.Send(new SignIn()));
   }

   [Fact]
   public async Task A_viewer_reads_but_does_not_write()
   {
      var (dispatcher, user) = Build();
      user.SignIn("u", "Ana", "ws", WorkspaceRole.Viewer);

      Assert.Equal("read", await dispatcher.Send(new Read()));
      var failure = await Assert.ThrowsAsync<AppException>(() => dispatcher.Send(new Write("x")));
      Assert.Equal(403, failure.Status);
   }

   [Fact]
   public async Task An_editor_writes()
   {
      var (dispatcher, user) = Build();
      user.SignIn("u", "Ana", "ws", WorkspaceRole.Editor);
      Assert.Equal("written", await dispatcher.Send(new Write("x")));
   }

   [Fact]
   public async Task An_api_token_cannot_do_what_is_reserved_to_people()
   {
      var (dispatcher, user) = Build();
      user.SignInWithToken("u", "Ana", "ws", WorkspaceRole.Editor, tokenId: 7, tokenName: "agente");

      Assert.Equal("written", await dispatcher.Send(new Write("x")));
      var failure = await Assert.ThrowsAsync<AppException>(() => dispatcher.Send(new ManageAccount()));
      Assert.Equal(403, failure.Status);
   }

   [Fact]
   public async Task Invalid_input_stops_before_the_handler_with_a_message_per_field()
   {
      var (dispatcher, user) = Build();
      user.SignIn("u", "Ana", "ws", WorkspaceRole.Editor);

      var failure = await Assert.ThrowsAsync<AppException>(() => dispatcher.Send(new Write(" ")));
      Assert.Equal(400, failure.Status);
      Assert.Equal("validation", failure.Code);
      Assert.Contains("text", failure.Errors!.Keys);
   }

   [Fact]
   public async Task Authorization_comes_before_validation()
   {
      var (dispatcher, user) = Build();
      user.SignIn("u", "Ana", "ws", WorkspaceRole.Viewer);
      var failure = await Assert.ThrowsAsync<AppException>(() => dispatcher.Send(new Write(" ")));
      Assert.Equal(403, failure.Status);
   }
}
