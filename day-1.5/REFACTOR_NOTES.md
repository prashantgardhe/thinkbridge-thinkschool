# Refactoring Notes – Day 1.5

## Objective

Refactor the messiest business logic in the Order Management API using the Strategy Design Pattern, without changing the API's behaviour.

Day 1.5 starts from an exact copy of `day-1.4/refactored/OrderManagement`, plus the Day 1.4 test projects.

## 1. Original Problem

The discount rules lived in the legacy controller, `day-1.4/original/OrderController.cs`, as one chain of `if` statements inside `CreateOrder`:

```csharp
if (item.Quantity > 10) discount += product.Price * item.Quantity * .05m;
if (item.Quantity > 20) discount += product.Price * item.Quantity * .10m; // duplicate discount tier
...
if (subtotal > 1000) discount += subtotal * .03m;
if (customer.IsPreferred) discount += subtotal * .02m;
if (request.CouponCode != null) { ... discount += subtotal * coupon.DiscountPercent / 100m; }
if (discount > subtotal) discount = subtotal;
if (discount < 0) discount = 0;
```

Problems with this design:

- Every new discount means editing the same method, which breaks the Open/Closed Principle.
- No rule can be tested on its own. Each one is mixed in with validation, stock updates and persistence.

The Day 1.4 refactor did not carry these rules over. `OrderService.CreateAsync` set `Discount = 0m` and `Total = Subtotal`, so the discount logic was lost. The Day 1.4 notes do not mention this.

## 2. Why the Strategy Pattern

Each discount is an independent rule with the same shape: it reads the order and returns an amount, or 0 if it does not apply.

The legacy rules are **additive**. Every rule that applies contributes, then the total is capped. So `OrderService` does not pick one strategy: it runs every registered strategy and adds the results.

This means:

- Adding a rule means adding one class and one registration line. `OrderService` does not change.
- Each rule can be unit-tested on its own.
- The cap is applied in one place, so no rule repeats it.

## 3. Class Structure

All discount types are in `OrderManagement/Services/Discounts/`.

| Type | File | Responsibility |
|---|---|---|
| `IDiscountRule` | `IDiscountRule.cs` | The strategy interface: `decimal Calculate(DiscountContext context)`. Returns 0 when the rule does not apply. |
| `DiscountContext` | `IDiscountRule.cs` | Record holding `IReadOnlyList<DiscountLine> Lines` and `decimal Subtotal`. Every rule receives the same instance. |
| `DiscountLine` | `IDiscountRule.cs` | Immutable record `(int Quantity, decimal LineTotal)`. A copy of the line data a rule needs, so a rule cannot change the `OrderItem` objects that are saved. |
| `BulkQuantityDiscountRule` | `BulkQuantityDiscountRule.cs` | Per line: quantity over 10 gets 5% of the line total; quantity over 20 gets another 10%. |
| `LargeOrderDiscountRule` | `LargeOrderDiscountRule.cs` | Subtotal over 1000 gets 3% of the subtotal. |
| `OrderService` | `Services/OrderService.cs` | Receives `IEnumerable<IDiscountRule>`, builds the `DiscountContext`, adds the rule results and applies the cap. |

### Flow in `OrderService.CreateAsync`

1. Validate the items (unchanged from Day 1.4).
2. Build the `OrderItem`s. Every `UnitPrice` is `0m` (unchanged from Day 1.4; see Known Limitations).
3. `subtotal = items.Sum(x => x.LineTotal)`.
4. Copy each item into a `DiscountLine` and wrap the list with `AsReadOnly()`.
5. `CalculateDiscount(discountRules, new DiscountContext(lines, subtotal))`:
   - adds up `rule.Calculate(context)` for every rule;
   - returns `Math.Max(Math.Min(sum, subtotal), 0m)`, which caps at the subtotal first and then floors at 0, in the same order as the legacy code.
6. `Total = subtotal - discount`, then save and map, as before.

`CalculateDiscount` is `internal static`, not `private`, only so unit tests can call it with any subtotal. `OrderManagement.csproj` declares `<InternalsVisibleTo Include="OrderManagement.UnitTests" />`. No `public` API was added.

### Why `DiscountLine` instead of `OrderItem`

`OrderItem` has public setters. An earlier version passed the real items as `IReadOnlyList<OrderItem>`, and a rule could cast it back to `List<OrderItem>` or change `Quantity`. That change would then be saved. `DiscountLine` has no setters, and `AsReadOnly()` makes `Add` and the indexer setter throw `NotSupportedException`.

## 4. Dependency Injection

`Program.cs` registers each strategy against the same interface:

```csharp
builder.Services.AddSingleton<IDiscountRule, BulkQuantityDiscountRule>();
builder.Services.AddSingleton<IDiscountRule, LargeOrderDiscountRule>();
```

`OrderService` (scoped) asks for `IEnumerable<IDiscountRule>`, and the container injects every registered implementation.

- **Singleton** is safe because both rules are stateless.
- **Registration order does not matter**, because the results are added up.
- **To add a rule:** create a class that implements `IDiscountRule`, register it in `Program.cs`, and update the expected count in the integration test `DiscountRules_AreAllRegisteredInContainer`.

## 5. Decisions

| Decision | Detail |
|---|---|
| Quantity tiers stack | Quantity over 20 gets 5% + 10% = **15%**, as in the legacy code. The legacy comment calls this a "duplicate discount tier", but the behaviour was kept on purpose. |
| Only two rules ported | The bulk quantity rule and the large-order rule are the only ones the current model supports. |
| No rounding | Discounts are not rounded, as in the legacy code. A 1000.01 subtotal gives a large-order discount of `30.0003`. |
| Thresholds are strict | "Over 10", "over 20" and "over 1000" use `>`, as in the legacy code. A quantity of exactly 10 or 20, or a subtotal of exactly 1000, does not reach that tier. |

## 6. Tests

### Test project references

Both test projects were copied from Day 1.4 with `../../refactored/OrderManagement/OrderManagement.csproj`, a path that does not exist in Day 1.5, so they did not build. Both now reference `../../OrderManagement/OrderManagement.csproj`, the Day 1.5 API.

### Unit tests (`tests/OrderManagement.UnitTests`)

`DiscountRuleTests.cs`: each rule on its own.

- `BulkQuantityDiscountRule`: quantities 1, 10, 11, 20 and 21 (covering both boundaries and the 15% stacking), a sum across several lines, and a zero price.
- `LargeOrderDiscountRule`: subtotals 0, 1000 (boundary), 1000.01 (unrounded result 30.0003) and 2000.

`UnitTest1.cs` (`OrderServiceTests`):

- **Validation (from Day 1.4):** a valid order is saved and returned; empty items throw `ArgumentException`; a quantity of 0 throws `ArgumentException`.
- **Strategy wiring:** every rule receives the same `DiscountContext` with the expected `DiscountLine`; the lines passed to rules are read-only.
- **Discount cap** (`CalculateDiscount_CapsAtSubtotalAndFloorsAtZero`, 7 cases):

  | Rules total | Subtotal | Result | Case |
  |---|---|---|---|
  | 30 | 100 | 30 | under the subtotal |
  | 100 | 100 | 100 | equal to the subtotal |
  | 999 | 100 | 100 | over the subtotal: capped |
  | −50 | 100 | 0 | negative discount: floored |
  | 999 | −100 | 0 | negative subtotal |
  | −5 | −100 | 0 | negative subtotal and negative discount |
  | 0 | 0 | 0 | zero |

- **Adding and capping:** rules are added before the cap (40 + 70 against subtotal 100 gives 100); no rules gives 0; both real rules on one line (100 units, line total 1001) give 150.15 + 30.03 = 180.18.
- **Through `CreateAsync`:** a positive discount is capped to 0 and a negative one is floored to 0. The subtotal is always 0 there, because prices are 0.

### Integration tests (`tests/OrderManagement.IntegrationTests`)

- `PostOrder_ValidRequest_ReturnsCreatedAndCanBeRetrieved` (from Day 1.4).
- `DiscountRules_AreAllRegisteredInContainer`: DI resolves exactly the two rules.
- `PostOrder_QuantityAboveDiscountTiers_ResponseUnchangedWhilePricesAreZero`: an order of 25 units returns subtotal 0, discount 0, total 0 and status `Pending`, the same response as before the refactor.

### Results

Verified locally with the same commands as the CI workflow (`--configuration Release`):

- API build: succeeded, 0 warnings, 0 errors.
- Unit tests: 28 passed, 0 failed.
- Integration tests: 3 passed, 0 failed.

As a one-off check during the refactor (not part of the test suite), the original legacy discount formula and the new strategies were compared on 200,000 random orders. There were 0 differences.

## 7. Known Limitations

- **`UnitPrice = 0` is inherited, not new.** The Day 1.4 refactor has no product catalogue (no `Product` entity or `Products` table), so `OrderService` sets every `UnitPrice` to `0m`. That line comes from the Day 1.4 commit and was not changed here. As a result, every subtotal through the API is 0, every discount is capped to 0, and the API response is unchanged. The rules run on every order, but they only affect totals once real prices exist.
- **Customer and coupon rules are not ported.** The legacy 2% preferred-customer discount and the coupon percentage discount are **not implemented**. There is no `Customer` or `Coupon` entity, and the request has no `CouponCode`. Adding them would mean new entities and an API contract change.
- **No rounding.** Once prices are non-zero, discounts can have more than two decimal places. SQLite does not enforce the `HasPrecision(18, 2)` setting.
- **A missing registration fails silently.** If a rule is not registered, it is skipped with no error. The integration test that expects exactly two rules guards against this.
- **Future rules that need the database must be scoped.** A coupon rule that uses `OrdersDbContext` must not be registered as a singleton, or it would hold one `DbContext` for the whole application lifetime.
- **`CalculateDiscount` is visible to the unit test project** through `InternalsVisibleTo`. It is not part of the public API.
