namespace ArchLens.Domain.Enums;

public enum DependencyType
{
    ProjectReference,
    PackageReference,
    Inheritance,
    InterfaceImplementation,
    MethodInvocation,
    ConstructorInjection,
    PropertyDependency,
    FieldDependency,
    NamespaceUsage
}
