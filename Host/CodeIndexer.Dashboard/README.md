# CodeIndexer.Dashboard

Run `dotnet run --project Host/CodeIndexer.Dashboard` and open `http://127.0.0.1:5088`.
The dashboard listens on localhost and controls one worker process that it starts. It shows the current
pipeline stage and recent output, and sends a cooperative cancellation request when stopped. Closing the
dashboard also requests the worker to stop. Separately launched workers are not shown.

The repository catalog and dashboard settings are stored in the ignored `dashboard.local.json` file in
this project. On first use, values are initialized from the worker configuration. Starting a run saves
the current settings and passes them to the child worker as environment variables. Database connection
strings and credentials continue to come from the worker's `appsettings.Local.json` or environment.
Changing a storage provider may require updating its corresponding connection string in that file.
The dashboard is intended for local development from this source tree, not deployment as a public service.
