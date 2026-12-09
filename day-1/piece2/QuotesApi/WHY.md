# Why Rich Domain Model?

A rich domain model keeps business rules inside the entity instead of depending on controllers or other external code to enforce them.

In the anemic model, `Quote` was just a class containing properties with public setters. Anyone could create a quote with an empty author, very long text, or even modify the quote after creation.

After refactoring, the `Quote` entity controls its own rules.

- `Quote.Create()` ensures Author contains 1–200 characters and Text contains 1–1000 characters.
- Private setters prevent unwanted changes to entity properties.
- Text cannot be modified after creation.
- `Delete()` performs soft deletion instead of physically removing the quote.

**Example scenario:**

Suppose a user submits a quote containing 1,500 characters.

In the anemic model, if the controller forgets to validate the text length, the invalid quote could be saved to the database.

In the rich model, `Quote.Create()` rejects the quote because it exceeds the 1,000-character limit. Even if another developer creates a new API endpoint, the same business rule is enforced automatically.

The rich model makes the application safer, easier to maintain, and less dependent on developers remembering every validation rule in every controller.

**The main benefit:** The entity protects its own business rules.