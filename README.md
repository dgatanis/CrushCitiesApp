A fantasy football web application for viewing team rosters, league history, and player statistics. Integrated with the Sleeper API.

## Features
- REST API for retrieving league, team, and player data via Azure Functions
- Timer-triggered Azure Functions for synchronizing Sleeper API data with the database
- Interactive front-end built with C# and Blazor WebAssembly
- CI/CD pipeline using GitHub Actions for automated builds and deployments
- Cloud-hosted on Microsoft Azure with serverless architecture
- Azure SQL Database integration for persistent backend data storage

## Tech Stack
- .NET 10
- Blazor WebAssembly (WASM)
- Azure (App Service)
- Github Actions (CI/CD)
- Azure Functions
- Azure SQL Database

## Demo
Live: [https://gentle-smoke-09287550f.2.azurestaticapps.net](https://gentle-smoke-09287550f.2.azurestaticapps.net)


## Prerequisites
- .NET 10 SDK
- Blazor WASM
- Azure

## What I learned
- Designing and building REST APIs using .NET and Azure Functions
- Deploying and managing cloud applications in Microsoft Azure
- Implementing CI/CD pipelines using GitHub Actions for automated deployment
- Developing client-side applications with Blazor WebAssembly
- Connecting REST APIs to databases for reliable data persistence
- Implementing authentication and authorization - in development - with Microsoft Entra ID
- Caching database query results to reduce database I/O

## Future Improvements
- Migrate to server-side rendering for improved performance
- Add user input features (trade ratings, player ratings..)
