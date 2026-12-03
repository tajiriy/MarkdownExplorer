Imports System.IO
Imports System.Security.Cryptography

Namespace Index

    ''' <summary>
    ''' 通したバイトの SHA-256 を計算しながら、元のストリームに読み書きするストリーム（スナップショットのチェックサム。04 §4.5、M1-40・M1-41）。
    ''' 書くときは書いたバイトを、読むときは読んだバイトを数える。元のストリームは閉じない。
    ''' </summary>
    Friend NotInheritable Class HashingStream
        Inherits Stream

        Private ReadOnly _inner As Stream
        Private ReadOnly _hash As IncrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
        Private _position As Long

        Public Sub New(inner As Stream)
            If inner Is Nothing Then Throw New ArgumentNullException(NameOf(inner))
            _inner = inner
        End Sub

        ''' <summary>ここまでに通したバイトの SHA-256（32 バイト）。呼ぶと計算をやり直す（続けて通したバイトは、新しい計算に入る）。</summary>
        Public Function GetHashAndReset() As Byte()
            Return _hash.GetHashAndReset()
        End Function

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return _inner.CanRead
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return _inner.CanWrite
            End Get
        End Property

        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property

        ''' <summary>通したバイト数。</summary>
        Public Overrides Property Position As Long
            Get
                Return _position
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Sub Flush()
            _inner.Flush()
        End Sub

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Dim readCount As Integer = _inner.Read(buffer, offset, count)
            If readCount > 0 Then
                _hash.AppendData(buffer, offset, readCount)
                _position += readCount
            End If
            Return readCount
        End Function

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            _inner.Write(buffer, offset, count)
            _hash.AppendData(buffer, offset, count)
            _position += count
        End Sub

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _hash.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Namespace
