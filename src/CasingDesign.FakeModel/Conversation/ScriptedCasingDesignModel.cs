using System.Text.Json;
using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using CasingDesign.Core.Tools;

namespace CasingDesign.FakeModel.Conversation;

/// <summary>假模型的固定推进阶段，顺序即脚本中的工具调用顺序。</summary>
public enum FakeModelStage
{
    AwaitingProfile = 0,
    BottomUp = 1,
    TopDown = 2,
    Reconcile = 3,
    Validate = 4,
    Cost = 5,
    Done = 6
}

/// <summary>
/// 固定回复的假模型实现。状态完全由已完成的工具调用集合驱动（无外部副作用），
/// 保证相同输入产生相同脚本；工具参数以 JSON 字符串承载，模拟真实 function-calling。
/// </summary>
public sealed class ScriptedCasingDesignModel : ICasingDesignModel
{
    public string ModelName => "fake-scripted-model-v1";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ChatMessage Respond(
        IReadOnlyList<ChatMessage> history,
        PressureProfile? profile,
        DesignConstraints constraints,
        IReadOnlyDictionary<string, ToolResult> latestToolResults)
    {
        if (profile is null)
        {
            return ChatMessage.Assistant(
                "尚未获得有效的邻井压力剖面，请先口述各层段的孔隙压力与破裂压力（深度+孔隙+破裂，每行一个控制点）。");
        }

        var stage = DetermineStage(latestToolResults);

        return stage switch
        {
            FakeModelStage.BottomUp => CallDesignTool(
                "design_bottom_up", profile, constraints,
                "我先按自下而上路线，从目标井深逐段上提套管鞋，使套管层数最少。"),
            FakeModelStage.TopDown => CallDesignTool(
                "design_top_down", profile, constraints,
                "再按自上而下路线，从导管鞋向深推进，约束突破前下入下一层套管。"),
            FakeModelStage.Reconcile => CallReconcile(profile, constraints, latestToolResults),
            FakeModelStage.Validate => CallValidate(profile, constraints, latestToolResults),
            FakeModelStage.Cost => CallCost(latestToolResults),
            _ => FinalSummary(latestToolResults)
        };
    }

    private static FakeModelStage DetermineStage(IReadOnlyDictionary<string, ToolResult> results)
    {
        if (!results.ContainsKey("design_bottom_up")) return FakeModelStage.BottomUp;
        if (!results.ContainsKey("design_top_down")) return FakeModelStage.TopDown;
        if (!results.ContainsKey("reconcile_designs")) return FakeModelStage.Reconcile;
        if (!results.ContainsKey("validate_program")) return FakeModelStage.Validate;
        if (!results.ContainsKey("estimate_cost")) return FakeModelStage.Cost;
        return FakeModelStage.Done;
    }

    private static ChatMessage CallDesignTool(
        string tool, PressureProfile profile, DesignConstraints constraints, string narration)
    {
        var args = JsonSerializer.Serialize(new
        {
            pressure_profile = profile,
            constraints
        }, JsonOpts);
        return ChatMessage.Assistant(narration, [new ModelToolCall(tool, args)]);
    }

    private static ChatMessage CallReconcile(
        PressureProfile profile, DesignConstraints constraints,
        IReadOnlyDictionary<string, ToolResult> results)
    {
        var bu = results["design_bottom_up"].Payload as CasingDesignResult;
        var td = results["design_top_down"].Payload as CasingDesignResult;
        var args = JsonSerializer.Serialize(new
        {
            pressure_profile = profile,
            constraints,
            bottom_up_result = bu,
            top_down_result = td
        }, JsonOpts);
        return ChatMessage.Assistant(
            "两套方案已出。我来权衡分歧：关井承压约束要求鞋深宁深勿浅，先取较深鞋深再整体复验。",
            [new ModelToolCall("reconcile_designs", args)]);
    }

    private static ChatMessage CallValidate(
        PressureProfile profile, DesignConstraints constraints,
        IReadOnlyDictionary<string, ToolResult> results)
    {
        var reconcile = results["reconcile_designs"].Payload as ReconciliationReport;
        var args = JsonSerializer.Serialize(new
        {
            pressure_profile = profile,
            constraints,
            candidate = reconcile?.Reconciled
        }, JsonOpts);
        return ChatMessage.Assistant(
            "对协调后的套管程序做整体复验，逐层核对防喷、防漏、防粘卡与关井鞋部承压。",
            [new ModelToolCall("validate_program", args)]);
    }

    private static ChatMessage CallCost(IReadOnlyDictionary<string, ToolResult> results)
    {
        var reconcile = results["reconcile_designs"].Payload as ReconciliationReport;
        var args = JsonSerializer.Serialize(new { candidate = reconcile?.Reconciled }, JsonOpts);
        return ChatMessage.Assistant(
            "最后估算方案相对成本，用于层数与经济性的权衡说明。",
            [new ModelToolCall("estimate_cost", args)]);
    }

    private static ChatMessage FinalSummary(IReadOnlyDictionary<string, ToolResult> results)
    {
        var reconcile = results["reconcile_designs"].Payload as ReconciliationReport;
        var validation = results["validate_program"];
        var cost = results["estimate_cost"];

        var text =
            "设计流程已完成。\n" +
            $"- 方案复验：{(validation.Ok ? "全部约束通过" : "存在约束违反，需人工复核")}\n" +
            $"- 权衡结论：{reconcile?.Summary}\n" +
            $"- 成本：{cost.Summary}\n" +
            "具体套管层次与每层下深见结构化设计报告。";
        return ChatMessage.Assistant(text);
    }
}
