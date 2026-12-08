\# AI Reflection – Day 1.5



During Day 1.5, I used Claude Code for refactoring and GitHub Copilot for test generation.



What did Claude get right?



Claude successfully refactored the discount calculation logic using the Strategy Pattern. It separated discount rules into independent classes such as `BulkQuantityDiscountRule` and `LargeOrderDiscountRule`. This makes adding new discount rules easier without modifying the main `OrderService` repeatedly.



Where would I have caught a bug Claude introduced?



I would carefully check the business calculations and existing behavior. One important limitation I noticed was that `UnitPrice` was still set to `0`, inherited from the earlier implementation. This means the actual order subtotal and calculated discounts remain zero. A successful build does not guarantee correct business behavior.



What did Copilot save me?



Copilot helped generate unit tests for invalid order quantities. It saved time by creating test structures using xUnit, including service initialization, request preparation, and exception assertions.



Where did Copilot suggest something subtly wrong?



The test comment initially described negative quantity validation while the input was zero. The test needed `Quantity = -1` to match its purpose. This reminded me to verify test data instead of blindly accepting suggestions.



Which tool would I reach for first at 2 AM debugging production?



I would first use Claude Code to investigate the issue and understand the related code. I would then use Copilot for focused test suggestions. However, I would verify every proposed change and run the tests before accepting it.

