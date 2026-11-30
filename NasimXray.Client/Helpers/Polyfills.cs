// The C# `required` modifier needs these two marker types, which only exist from .NET 7. The project targets .NET 6,
// so they are declared here; the compiler recognises them by name.
namespace System.Runtime.CompilerServices
{
    internal sealed class RequiredMemberAttribute : Attribute
    {
    }

    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName)
        {
            FeatureName = featureName;
        }

        public string FeatureName { get; }
    }
}
