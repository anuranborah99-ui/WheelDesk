# Security

Only the [latest release](../../releases/latest) of WheelDesk gets fixes.

## Report a problem

Please do not open a public issue for a security problem. Use **Security > Report a vulnerability** on this repository's page. If that button is missing, open an issue that only says you found one, without details.

## Check a download

Releases are built by GitHub Actions from the code in this repository. GitHub signs a record of each build, from the first version published in January 2027 that has one. With the [GitHub CLI](https://cli.github.com):

```
gh attestation verify WheelDesk.exe --repo anuranborah99-ui/wheeldesk
```
