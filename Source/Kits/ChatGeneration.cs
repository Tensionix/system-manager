namespace AudionSystemManager.Kits;

// Only the owned Web chat uses these per-request settings. IDE clients keep their own budgets.
internal sealed record ChatGeneration(int Limit, string Effort = "auto", int Budget = 0, bool Json = false, string ScriptFilter = "off")
{
    internal sealed record Capabilities(int[] Limits, string[] Efforts, bool Budgets, bool Json, int DefaultLimit, bool ScriptGuard)
    {
        public bool Accepts(ChatGeneration value) =>
            (value.ScriptFilter=="off" || ScriptGuard && value.ScriptFilter is "auto" or "ban-cjk") &&
            Limits.Contains(value.Limit) && Efforts.Contains(value.Effort) && (!value.Json || Json) &&
            (value.Budget == 0 || Budgets && value.Effort != "off" &&
                (value.Budget == -1 || value.Budget > 0 && value.Budget < value.Limit));
    }

    public static Capabilities For(LocalServer.Launch server)
    {
        var model = server.Model;
        int[] limits = [1024, 2048, 4096, 8192, 16384, 32768, 65536];
        var qwen = model.Id == LocalServer.QwenId;
        var glimmer=Glimmer.Is(model.Id);
        var supported = glimmer || qwen || model.Engine is "Basalt" or "llama.cpp";
        var fixedVision = model.Engine == "llama.cpp" && server.WithImages && model.Id.StartsWith("gemma-");
        string[] levels = !supported || fixedVision ? ["auto"] :
            glimmer ? ["medium","auto","low","high","xhigh"] :
            qwen ? ["high", "auto", "off", "low", "xhigh"] :
            model.Id.StartsWith("gemma-") ? ["auto", "on", "off"] :
            model.Id == "qwen4-basalt" ? ["auto", "off", "low", "high", "xhigh"] :
            ["auto", "minimal", "low", "medium", "high", "xhigh"];
        var allowed = limits.Where(v => v < server.Context).ToArray();
        return new(allowed, levels, supported && !fixedVision && !glimmer, supported && !qwen && !glimmer,
            allowed.Last(v => v <= Math.Min(glimmer ? 8192 : qwen ? 32768 : 16384, server.Context / 2)), model.Id=="qwen4-basalt");
    }

    public Dictionary<string,object> Request(LocalServer.Launch server, object messages)
    {
        if (!For(server).Accepts(this)) throw new InvalidDataException("Invalid Web chat settings");
        var llama = server.Model.Engine == "llama.cpp";
        var body = new Dictionary<string,object> {
            ["model"]=server.Model.Id, ["stream"]=true, ["messages"]=messages, ["max_tokens"]=Limit
        };
        if (server.Model.Engine != "Strata" || Glimmer.IsStrata(server.Model.Id)) body["stream_options"] = new { include_usage = true };
        if (ScriptFilter!="off") body["script_filter"] = ScriptFilter;
        if (Json) body["response_format"] = new { type = "json_object" };
        if (Budget != 0) body[llama ? "reasoning_budget" : "reasoning_budget_tokens"] = Budget;
        if (server.Model.Id == LocalServer.QwenId && Effort != "auto") body["reasoning_effort"] = Effort;
        else if (Effort is "on" or "off")
            body["chat_template_kwargs"] = new { enable_thinking = Effort == "on" };
        else if (Effort != "auto")
        {
            if (llama) body["chat_template_kwargs"] = new { reasoning_effort = Effort };
            else body["reasoning_effort"] = Effort;
        }
        return body;
    }
}
