# .NET Coding & Architecture Standards

1. **Runtime & Target Framework**: All projects in the solution must target **.NET Core 11 (`net11.0`)**.
2. **Dependency Injection (DI) is King**: If functionality or state needs to be shared among microservices or components, always opt for Dependency Injection using interface abstractions (interface injection).
3. **Environment Configuration & Project Settings**: Project settings must be stored in two environment-specific files: `appsettings.test.json` and `appsettings.production.json`. These configuration files are responsible for providing and injecting database connection sources and API keys.
