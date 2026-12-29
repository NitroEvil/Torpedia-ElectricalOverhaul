using Torpedia;

namespace TorpediaElectricalOverhaul.Tests;

internal sealed class FakeDevice : IDeviceHandle
{
    public PoweredDevice? Device => null;

    public double Power { get; set; } = 1;

    public int Writes { get; set; }

    public double Signal { get; set; }

    public double? RecordedBefore { get; set; }

    public bool Busy { get; set; }
}

internal sealed class FakeSignal : Signal
{
    public override string Id { get; } = $"test.{Guid.NewGuid()}";

    public override ParamSpec Value { get; } = new("Signal", ValueKind.Number);

    public double Current { get; set; }

    public bool EachDevice { get; set; }

    public override bool PerDevice => EachDevice;

    public bool Throws { get; set; }

    public override bool TryRead(in RuleContext context, out double value)
    {
        value = context.Handle is FakeDevice device ? device.Signal : Current;
        return Throws ? throw new InvalidOperationException("boom") : true;
    }
}

internal sealed class FakePower : Setting
{
    public override string Id { get; } = $"test.{Guid.NewGuid()}";

    public override ParamSpec Value { get; } = new("Power", ValueKind.Bool);

    public override bool AppliesTo(in RuleContext context) => true;

    public override double Read(in RuleContext context) => ((FakeDevice)context.Handle!).Power;

    public override bool TryReadBeforeHold(in RuleContext context, out double value)
    {
        var recorded = ((FakeDevice)context.Handle!).RecordedBefore;
        value = recorded ?? 0;
        return recorded is not null;
    }

    public override bool CanWrite(in RuleContext context, double value) => !((FakeDevice)context.Handle!).Busy;

    public override void Write(in RuleContext context, double value)
    {
        var device = (FakeDevice)context.Handle!;
        device.Power = value;
        device.Writes++;
    }
}
