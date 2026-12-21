#:package Microsoft.CodeAnalysis.CSharp@5.9.0

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

var root = FindSolutionRoot(Environment.CurrentDirectory);
if (root == null)
{
    Console.Error.WriteLine("Run this from inside the GatherBuddyReborn folder.");
    return 1;
}

var projectDir = Path.Combine(root, "GatherBuddy");
var trees = new List<SyntaxTree>();
string[][] configurations = [[], ["DEBUG"]];
foreach (var symbols in configurations)
{
    var options = new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: symbols);
    foreach (var path in Directory.EnumerateFiles(projectDir, "*.cs", SearchOption.AllDirectories))
    {
        if (Path.GetRelativePath(projectDir, path).Split(Path.DirectorySeparatorChar)[0] is "obj" or "bin")
        {
            continue;
        }

        trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path));
    }
}

var constants = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
foreach (var tree in trees)
{
    foreach (var field in tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
    {
        if (!field.Modifiers.Any(SyntaxKind.ConstKeyword))
        {
            continue;
        }

        foreach (var variable in field.Declaration.Variables)
        {
            if (variable.Initializer?.Value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
            {
                if (!constants.TryGetValue(variable.Identifier.ValueText, out var values))
                {
                    constants[variable.Identifier.ValueText] = values = new HashSet<string>(StringComparer.Ordinal);
                }

                values.Add(literal.Token.ValueText);
            }
        }
    }
}

var texts = new SortedSet<string>(StringComparer.Ordinal);
foreach (var tree in trees)
{
    foreach (var node in tree.GetRoot().DescendantNodes())
    {
        switch (node)
        {
            case InvocationExpressionSyntax
            {
                ArgumentList.Arguments.Count: > 0,
                Expression: MemberAccessExpressionSyntax
                {
                    Expression: IdentifierNameSyntax { Identifier.ValueText: "Loc" },
                    Name.Identifier.ValueText: "T" or "F" or "N" or "TOrNull"
                }
            } call:
                Collect(call.ArgumentList.Arguments[0].Expression);
                break;
            case AttributeSyntax attribute when attribute.ArgumentList != null:
                var name = attribute.Name.ToString();
                if (name is "Setting" or "SettingAttribute")
                {
                    var positional = 0;
                    foreach (var argument in attribute.ArgumentList.Arguments)
                    {
                        if (argument.NameEquals == null && argument.NameColon == null && positional++ < 2)
                        {
                            Collect(argument.Expression);
                        }
                    }
                }
                else if (name is "SettingRange" or "SettingRangeAttribute")
                {
                    foreach (var argument in attribute.ArgumentList.Arguments)
                    {
                        if (argument.NameEquals?.Name.Identifier.ValueText == "Unit")
                        {
                            Collect(argument.Expression);
                        }
                    }
                }

                break;
        }
    }
}

var outputPath = Path.Combine(root, "Localization", "en.json");
var buffer = new MemoryStream();
using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
{
    writer.WriteStartObject();
    foreach (var text in texts)
    {
        writer.WriteString(text, text);
    }

    writer.WriteEndObject();
}

File.WriteAllText(outputPath, Encoding.UTF8.GetString(buffer.ToArray()) + "\n", new UTF8Encoding(false));
Console.WriteLine($"Wrote {texts.Count} strings to {outputPath}");
return 0;

void Collect(ExpressionSyntax expression)
{
    foreach (var text in Resolve(expression))
    {
        Add(text);
    }
}

IEnumerable<string> Resolve(ExpressionSyntax expression)
{
    switch (expression)
    {
        case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
            return [literal.Token.ValueText];
        case ParenthesizedExpressionSyntax parenthesized:
            return Resolve(parenthesized.Expression);
        case ConditionalExpressionSyntax conditional:
            return Resolve(conditional.WhenTrue).Concat(Resolve(conditional.WhenFalse));
        case SwitchExpressionSyntax switchExpression:
            return switchExpression.Arms.SelectMany(arm => Resolve(arm.Expression));
        case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
            var left = Resolve(binary.Left).ToList();
            var right = Resolve(binary.Right).ToList();
            return left.Count == 1 && right.Count == 1 ? [left[0] + right[0]] : [];
        case CollectionExpressionSyntax collection:
            return collection.Elements.OfType<ExpressionElementSyntax>().SelectMany(element => Resolve(element.Expression));
        case IdentifierNameSyntax identifier when constants.TryGetValue(identifier.Identifier.ValueText, out var values):
            return values;
        case MemberAccessExpressionSyntax member when constants.TryGetValue(member.Name.Identifier.ValueText, out var values):
            return values;
        default:
            return [];
    }
}

void Add(string text)
{
    foreach (var c in text)
    {
        if (char.IsLetter(c))
        {
            texts.Add(text);
            return;
        }
    }
}

static string? FindSolutionRoot(string start)
{
    for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "GatherBuddy.sln")))
        {
            return dir.FullName;
        }
    }

    return null;
}
