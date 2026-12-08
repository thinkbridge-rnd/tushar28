# Domain Unit Testing

## Overview
Independent unit tests for the `Collection` aggregate using xUnit and FluentAssertions.

## Invariants Tested
- Empty collection name throws an exception.
- Name exceeding 80 characters throws an exception.
- Adding the 51st item throws an exception.
- Duplicate QuoteId throws an exception.
- Removing a non-existent item throws an exception.
- Adding and then removing an item leaves zero items.

## Test Results

```text
Test Run Successful.
Total tests: 8
Passed: 8
Failed: 0
Skipped: 0

Domain execution time: 0.036 ms
Target: < 50 ms
Status: PASSED
```

## Test Execution

Run from this directory:

```bash
dotnet test
```

## Testing Approach
- Direct testing of the domain aggregate.
- No DbContext or database dependencies.
- No test fixtures or setup methods.
- Arrange–Act–Assert pattern.
- Stopwatch used to measure domain execution time.