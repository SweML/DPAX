# Repository signing certificates

If packages on this feed are repository-signed by an external publishing pipeline, configure the public certificates that pipeline uses. Dpax serves DER certificates and their SHA-256 fingerprints through the HTTPS service index.

```json
{
  "RepositorySignatures": {
    "CertificateFiles": [
      "certificates/repository-2026.cer",
      "certificates/repository-2027.cer"
    ]
  }
}
```

Paths are relative to the application content root unless they are absolute. Restart Dpax after updating the list. This feature publishes public certificates for an external signer. Dpax accepts unsigned packages and reports `allRepositorySigned` as `false`.
