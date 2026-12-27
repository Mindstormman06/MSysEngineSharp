using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>A parameter whose value an expression works out each time before its node runs (what Element::allocExpression makes).</summary>
internal sealed class AIExpressionItem(string name, AIType type, bool isProperty, AIExpression expression)
{
    public string Name { get; } = name;
    public AIType Type { get; } = type;
    public bool IsProperty { get; } = isProperty;
    public AIExpression Expression { get; } = expression;
    /// <summary>What the expression takes: the output of another node.</summary>
    public AIRef? Input;
    public AICell Output { get; } = new(type);
    /// <summary>What it remembers from one time to the next.</summary>
    public byte[] Storage { get; } = new byte[expression.Storage32 + 16];
}

/// <summary>The expressions of one node or attachment, and how parameters find their values.</summary>
public abstract class AIParameters(AIContext context)
{
    internal static readonly AIType[] OutputTypes = [AIType.Pointer, AIType.Pointer, AIType.Bool, AIType.Int, AIType.Float, AIType.String, AIType.Vector3];      // by the numbers of expressions
    private readonly List<AIExpressionItem> _items = [];
    public AIContext Context { get; } = context;
    private protected bool HasExpressions => _items.Count > 0;

    private protected AIRef Resolve(string name, AIType type, bool isProperty, AIValueFlags flags, object? value, AIRef? input = null)
    {
        switch (flags.Source)
        {
            case AIValueSource.Expression:
                var item = _items.Find(i => i.Name == name && i.Type == type && i.IsProperty == isProperty);
                if (item == null) _items.Add(item = new(name, type, isProperty, Context.File.Expressions!.All[flags.Index]));
                item.Input = input; return new(item.Output);
            case AIValueSource.Blackboard:
                return type == AIType.Float && flags.VectorPart > 0 ? new(Context.Blackboard[AIType.Vector3, flags.Index], flags.VectorPart - 1) : new(Context.Blackboard[type, flags.Index]);
            default: return new(AICell.Of(type, value));
        }
    }

    /// <summary>evaluateExpression (0x7100ab31e4, for attachments 0x71007504f0).</summary>
    /// <param name="enters">Its node is entered now. Then the first part of the expression runs too, and IsEnter() is true.</param>
    protected internal virtual void Evaluate(bool enters)
    {
        var node = this as ExpressionNode;      // its expressions work on its own inputs and outputs (Element_Expression::evaluateExpression 0x7100a33284)
        foreach (var i in _items) { if (enters && i.Expression.Setup.Count > 0) Context.Machine.Run(i.Expression.Setup, i, enters, node); Context.Machine.Run(i.Expression.Main, i, enters, node); }
    }
}
