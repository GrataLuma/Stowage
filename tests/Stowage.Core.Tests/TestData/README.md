# age test vectors

`age-cctv/` is an unmodified copy of a part of `age/testdata` from <https://github.com/C2SP/CCTV>,
commit `b88c4b206254ac543df240097e0f1fcc6a664821`. License: 0BSD, CC0 1.0 or Unlicense, to your choice.

Included are the vectors for the header, the scrypt recipient and the payload. Vectors for armor, X25519 and
hybrid recipients are left out, because Stowage does not implement those parts of the format. Payload vectors
that use an X25519 recipient are run with the file key stated in the vector.
