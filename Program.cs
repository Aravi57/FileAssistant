class Program
{
    static async Task Main(string[] args)
    {
        var fileService = new FileService();
        var multiLlmService = new MultiLlmService();

        Console.WriteLine("File assistant");
        Console.WriteLine("Enter a plain-English file request. Type 'exit' to quit.");

        while (true)
        {
            Console.WriteLine();
            Console.Write("Request> ");
            var userQuery = Console.ReadLine();

            if (string.IsNullOrWhiteSpace(userQuery))
            {
                continue;
            }

            if (string.Equals(userQuery, "exit", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            try
            {
                var plan = await multiLlmService.RouteFileCommandAsync(userQuery);
                Console.WriteLine($"Action: {plan.Action}");
                Console.WriteLine($"Path: {plan.Path}");
                if (!string.IsNullOrWhiteSpace(plan.Reason))
                {
                    Console.WriteLine($"Reason: {plan.Reason}");
                }

                var result = ExecutePlan(fileService, plan);
                Console.WriteLine(result);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
            }
        }
    }

    private static string ExecutePlan(FileService fileService, FileActionPlan plan)
    {
        return plan.Action switch
        {
            "list_files" => FormatLines(fileService.ListFiles(plan.Path), "Files"),
            "list_directories" => FormatLines(fileService.ListDirectories(plan.Path), "Directories"),
            "read_file" => fileService.ReadFile(plan.Path),
            "write_file" => ConfirmAndExecute(
                $"Write to '{plan.Path}'",
                () => fileService.WriteFile(plan.Path, plan.Content)),
            "delete_file" => ConfirmAndExecute(
                $"Delete '{plan.Path}'",
                () => fileService.DeleteFile(plan.Path)),
            "unknown" => "I could not map that request to a supported file action.",
            _ => $"Unsupported action '{plan.Action}'."
        };
    }

    private static string ConfirmAndExecute(string label, Func<string> action)
    {
        Console.Write($"{label}? [y/N]: ");
        var answer = Console.ReadLine();
        if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase))
        {
            return "Cancelled.";
        }

        return action();
    }

    private static string FormatLines(IEnumerable<string> items, string header)
    {
        var list = items.ToArray();
        if (list.Length == 0)
        {
            return $"{header}: none";
        }

        return $"{header}:{Environment.NewLine}- {string.Join($"{Environment.NewLine}- ", list)}";
    }
}
