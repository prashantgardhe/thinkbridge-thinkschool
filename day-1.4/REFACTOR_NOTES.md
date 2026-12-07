# Refactoring Notes – Day 1.4

## Objective

The objective of this task was to refactor a poorly designed OrderController into a maintainable, testable and scalable ASP.NET Core Web API using Controller, Service and Repository layers.

## Identified Code Smells

| No. | Code Smell | Consequence | Intended Fix |
|---|---|---|---|
| 1 | God Method | One method handles too many responsibilities. | Split responsibilities into separate layers. |
| 2 | Violation of Single Responsibility Principle | Controller handles HTTP, business logic and database operations. | Move business logic into OrderService. |
| 3 | Tight Coupling | Controller directly depends on database implementation. | Introduce repository interfaces and dependency injection. |
| 4 | Empty Catch Blocks | Exceptions are silently swallowed. | Remove unnecessary catches or log and rethrow specific exceptions. |
| 5 | Synchronous EF Core Calls | Database operations can block threads. | Use asynchronous EF Core methods. |
| 6 | Missing Cancellation Support | Requests cannot properly cancel ongoing database work. | Pass CancellationToken through all layers. |
| 7 | Weak Response Types | Returning object makes API contracts unclear. | Use strongly typed response DTOs. |
| 8 | Mixed Validation and Business Logic | Validation becomes difficult to maintain and test. | Separate request validation from business rules. |
| 9 | Off-by-One Error | Incorrect boundary handling can produce wrong results. | Correct the boundary condition and add tests. |
| 10 | Potential Null Reference | Accessing missing objects can cause runtime exceptions. | Check null values and return appropriate results. |
| 11 | Duplicate Logic | Repeated calculations make maintenance difficult. | Extract reusable business logic into services. |
| 12 | Poor Exception Handling | Unexpected failures become difficult to diagnose. | Add appropriate exception handling and structured logging. |

## Refactoring Performed

- Separated HTTP handling into OrdersController.
- Moved business logic into OrderService.
- Moved database operations into OrderRepository.
- Introduced interfaces and dependency injection.
- Replaced synchronous database operations with asynchronous operations.
- Added CancellationToken support.
- Used strongly typed request and response models.
- Improved validation and exception handling.
- Added unit and integration test projects.

## Testing

The API was manually tested using Postman and PowerShell.

Automated testing includes:
- Unit tests for service/business logic.
- Integration tests using WebApplicationFactory.

## Outcome

The refactored implementation provides better separation of concerns, maintainability, testability and error handling while preserving the intended order-management functionality and correcting identified defects.