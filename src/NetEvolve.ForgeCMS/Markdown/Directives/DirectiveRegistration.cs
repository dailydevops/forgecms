namespace NetEvolve.ForgeCMS.Markdown.Directives;

using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One directive: its slot type and a model binder that is compiled once at registration.</summary>
internal sealed class DirectiveRegistration
{
    private readonly Func<IReadOnlyDictionary<string, string>, RenderFragment, string?, ForgeModel> _bind;

    private DirectiveRegistration(
        string name,
        Type slot,
        Func<IReadOnlyDictionary<string, string>, RenderFragment, string?, ForgeModel> bind
    )
    {
        Name = name;
        Slot = slot;
        _bind = bind;
    }

    internal string Name { get; }

    internal Type Slot { get; }

    internal ForgeModel Bind(
        IReadOnlyDictionary<string, string> attributes,
        RenderFragment content,
        string? language = null
    ) => _bind(attributes, content, language);

    internal static DirectiveRegistration Create(string name, Type directive)
    {
        if (!DirectiveSyntax.IsValidName(name))
        {
            throw new ArgumentException(
                $"The directive name '{name}' is invalid; use letters, digits and '-' only.",
                nameof(name)
            );
        }

        var model = ModelTypeOf(directive);
        var constructors = model.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        if (constructors is not [var constructor])
        {
            throw new ArgumentException(
                $"The model {model.Name} of directive '{name}' must have exactly one public constructor.",
                nameof(directive)
            );
        }

        var attributes = Expression.Parameter(typeof(IReadOnlyDictionary<string, string>));
        var content = Expression.Parameter(typeof(RenderFragment));
        var language = Expression.Parameter(typeof(string));
        var arguments = new List<Expression>();
        foreach (var parameter in constructor.GetParameters())
        {
            if (parameter.ParameterType == typeof(string))
            {
                arguments.Add(Expression.Call(AttributeOrEmpty, attributes, Expression.Constant(parameter.Name)));
            }
            else if (parameter.ParameterType == typeof(RenderFragment) && !arguments.Contains(content))
            {
                arguments.Add(content);
            }
            else
            {
                throw new ArgumentException(
                    $"Constructor parameter '{parameter.Name}' of {model.Name} (directive '{name}') is not supported; "
                        + "use string parameters and at most one RenderFragment.",
                    nameof(directive)
                );
            }
        }

        // A model with a settable string Language receives the page language; other models are bound as before.
        Expression created = Expression.New(constructor, arguments);
        if (
            model.GetProperty(LanguageProperty, BindingFlags.Public | BindingFlags.Instance)
                is { CanWrite: true } property
            && property.PropertyType == typeof(string)
        )
        {
            created = Expression.MemberInit((NewExpression)created, Expression.Bind(property, language));
        }

        var body = Expression.Convert(created, typeof(ForgeModel));
        var bind = Expression
            .Lambda<Func<IReadOnlyDictionary<string, string>, RenderFragment, string?, ForgeModel>>(
                body,
                attributes,
                content,
                language
            )
            .Compile();
        return new DirectiveRegistration(name, directive, bind);
    }

    private const string LanguageProperty = "Language";

    private static readonly MethodInfo AttributeOrEmpty = typeof(DirectiveRegistration).GetMethod(
        nameof(GetAttributeOrEmpty),
        BindingFlags.NonPublic | BindingFlags.Static
    )!;

    private static string GetAttributeOrEmpty(IReadOnlyDictionary<string, string> attributes, string name) =>
        attributes.TryGetValue(name, out var value) ? value : string.Empty;

    private static Type ModelTypeOf(Type directive)
    {
        for (var type = directive.BaseType; type is not null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ForgeDirective<>))
            {
                return type.GetGenericArguments()[0];
            }
        }

        throw new ArgumentException(
            $"{directive.Name} does not derive from ForgeDirective<TModel>.",
            nameof(directive)
        );
    }
}
