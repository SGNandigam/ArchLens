using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using ArchLens.Infrastructure.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using DomainTypeKind = ArchLens.Domain.Enums.TypeKind;

namespace ArchLens.Tests.Analyzers;

public class TypeAnalyzerTests
{
    private readonly RoslynTypeAnalyzer _analyzer;
    private readonly RoslynMethodAnalyzer _methodAnalyzer;

    public TypeAnalyzerTests()
    {
        _methodAnalyzer = new RoslynMethodAnalyzer(NullLogger<RoslynMethodAnalyzer>.Instance);
        _analyzer = new RoslynTypeAnalyzer(_methodAnalyzer, NullLogger<RoslynTypeAnalyzer>.Instance);
    }

    [Fact]
    public void Analyze_ClassWithMembers_ExtractsCorrectly()
    {
        // Arrange
        var source = @"
namespace TestNamespace
{
    public class UserService
    {
        private readonly IUserRepository _repo;

        public UserService(IUserRepository repo)
        {
            _repo = repo;
        }

        public void CreateUser(string name) { }
        public int GetUserCount() { return 0; }
    }

    public interface IUserRepository { }
}";
        var (symbol, semanticModel) = CompileAndGetType(source, "UserService");

        // Act
        var result = _analyzer.Analyze(symbol!, semanticModel!);

        // Assert
        Assert.Equal("UserService", result.Name);
        Assert.Equal(DomainTypeKind.Class, result.Kind);
        Assert.Equal(AccessModifier.Public, result.AccessModifier);
        Assert.Equal("TestNamespace", result.Namespace);
        Assert.True(result.Methods.Count >= 2); // CreateUser, GetUserCount + constructor
        Assert.Single(result.Fields);
        Assert.Equal("_repo", result.Fields[0].Name);
    }

    [Fact]
    public void Analyze_Interface_ExtractsCorrectly()
    {
        var source = @"
namespace TestNamespace
{
    public interface IOrderService
    {
        void PlaceOrder(int orderId);
        bool CancelOrder(int orderId);
    }
}";
        var (symbol, semanticModel) = CompileAndGetType(source, "IOrderService");

        var result = _analyzer.Analyze(symbol!, semanticModel!);

        Assert.Equal("IOrderService", result.Name);
        Assert.Equal(DomainTypeKind.Interface, result.Kind);
        Assert.True(result.Methods.Count >= 2);
    }

    [Fact]
    public void Analyze_ClassWithInheritance_ExtractsBaseAndInterfaces()
    {
        var source = @"
namespace TestNamespace
{
    public interface IEntity { }
    public class BaseEntity : IEntity { }
    public class User : BaseEntity { }
}";
        var (symbol, semanticModel) = CompileAndGetType(source, "User");

        var result = _analyzer.Analyze(symbol!, semanticModel!);

        Assert.Equal("User", result.Name);
        Assert.Contains("BaseEntity", result.BaseType!);
        Assert.Contains(result.ImplementedInterfaces, i => i.Contains("IEntity"));
    }

    [Fact]
    public void Analyze_ConstructorInjection_ExtractsParameters()
    {
        var source = @"
namespace TestNamespace
{
    public interface ILogger { }
    public interface IRepo { }

    public class MyService
    {
        public MyService(ILogger logger, IRepo repo) { }
    }
}";
        var (symbol, semanticModel) = CompileAndGetType(source, "MyService");

        var result = _analyzer.Analyze(symbol!, semanticModel!);

        Assert.Equal(2, result.ConstructorParameters.Count);
        Assert.Contains(result.ConstructorParameters, p => p.Name == "logger");
        Assert.Contains(result.ConstructorParameters, p => p.Name == "repo");
    }

    [Fact]
    public void Analyze_Struct_DetectsCorrectKind()
    {
        var source = @"
namespace TestNamespace
{
    public struct Point
    {
        public int X { get; set; }
        public int Y { get; set; }
    }
}";
        var (symbol, semanticModel) = CompileAndGetType(source, "Point");

        var result = _analyzer.Analyze(symbol!, semanticModel!);

        Assert.Equal(DomainTypeKind.Struct, result.Kind);
        Assert.Equal(2, result.Properties.Count);
    }

    private static (INamedTypeSymbol? symbol, SemanticModel? semanticModel) CompileAndGetType(string source, string typeName)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);
        var references = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location)
        };

        // Add runtime assembly references
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var runtimeRef = MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll"));

        var compilation = CSharpCompilation.Create("TestAssembly",
            [syntaxTree],
            [..references, runtimeRef],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var semanticModel = compilation.GetSemanticModel(syntaxTree);
        var typeSymbol = compilation.GetTypeByMetadataName($"TestNamespace.{typeName}");

        return (typeSymbol, semanticModel);
    }
}
