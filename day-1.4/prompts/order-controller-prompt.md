# Prompt: Generate a deliberately bad legacy OrderController

Act as a senior ASP.NET Core developer simulating poorly maintained legacy code written two years ago.

Generate a deliberately badly designed `OrderController.cs` for an ASP.NET Core 10 Web API using controllers (not minimal APIs). Aim for approximately 300 lines.

Requirements:
1. Put one giant `POST /api/orders` action in the controller and mix HTTP handling, validation, business rules, calculations, EF Core data access, inventory updates, logging, and response formatting inline.
2. Include four empty `catch { }` blocks that silently swallow exceptions.
3. Use synchronous EF Core operations (`FirstOrDefault`, `ToList`, `SaveChanges`) inside an `async` action.
4. Return `object` instead of a strongly typed response.
5. Do not use service or repository abstractions, cancellation tokens, or automated tests.
6. Include at least two subtle bugs: one off-by-one error involving quantity/stock/discount and one possible null-reference caused by accessing a possibly missing customer/product without checking for null.
7. Add realistic smells: duplicated logic, magic numbers, deeply nested conditionals, poor naming, long methods, and tight coupling.
8. Keep it realistic, not cartoonishly broken. Include the entity/request types needed by the sample in the same file if necessary so the code is understandable.
9. Do not refactor, explain, or fix anything. Output source code only.

Save the generated output unchanged as `original/OrderController.cs`. If the output is not near 300 lines or does not contain all four empty catches and both bugs, ask the coding assistant to revise it before saving.
