<br/>
<p align="center">
  <a href="https://github.com/HuskyNZ/url-shortner">
    <img src="https://serv.hnz.li/logo/default.png" alt="Logo" width="80" height="80">
  </a>

  <h3 align="center">HuskyNZ's Url Shortner</h3>
  <br>

</p>

![Contributors](https://img.shields.io/github/contributors/HuskyNZ/url-shortner?color=dark-green) ![Issues](https://img.shields.io/github/issues/HuskyNZ/url-shortner) ![License](https://img.shields.io/badge/license-source--available-blue)

## About The Project

A URL shortener built on **.NET 10**, split into three deployable services (public
web, admin console, and API) backed by **PostgreSQL**. It provides short-path
redirects, a public link listing, a password-protected link flow, an admin panel with
analytics, and an API-key–authenticated JSON API.

| Project | Role |
| --- | --- |
| `UrlShortener.Public` | Blazor SSR — public site, `/{id}` redirects, link hub |
| `UrlShortener.Admin` | Blazor Interactive Server — admin console |
| `UrlShortener.Api` | ASP.NET Core Web API — `/api/*`, API-key auth |
| `UrlShortener.Shared` | EF Core data layer, services, auth, caching |

## Built With

- [.NET 10](https://dotnet.microsoft.com/) — ASP.NET Core + Blazor
- [Entity Framework Core](https://learn.microsoft.com/ef/core/) + [Npgsql](https://www.npgsql.org/)
- [PostgreSQL](https://www.postgresql.org/)
- [Clarity Design System](https://clarity.design/) — styles and icons
- [Tailwind CSS](https://tailwindcss.com/) — Admin layout

## Roadmap

Improving Frondend 

## Contributing

Please reach out to mail@husky.nz with any feedback as this is just a public mirror

## License

This project is source-available, not open source. See [LICENSE](LICENSE) for the terms.

A public mirror is provided and there is no guarantee it will build

## Authors

- [HuskyNZ](https://www.husky.nz)

## Acknowledgements
- [@not-my-username](https://github.com/not-my-username)
