using CrestApps.OrchardCore.Verification;

if (args.Length > 0 && args[0] == "inventory")
{
    return InventoryCommand.Run([.. args.Skip(1)], Directory.GetCurrentDirectory(), Console.Out);
}

Console.WriteLine(InventoryCommand.Usage);

return 2;
